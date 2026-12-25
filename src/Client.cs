using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;

namespace Recall;

public record Frame(
    string Phase = "Waiting for League",
    string Account = "",
    string Mode = "",
    string Queue = "",
    string Role = "",
    string Champion = "",
    string Team = "",
    string Bench = "",
    string Game = "",
    string Rank = "",
    int? Points = null,
    string Result = "",
    DraftState? Draft = null,
    Inventory? Gear = null,
    bool Streaming = false,
    int? PartySize = null,
    GameDetails? Stats = null,
    string Assignment = "",
    Entry[]? History = null,
    string[]? EndpointHealth = null
);

public sealed class ReadyGate
{
    readonly object sync = new();
    CancellationTokenSource lifetime = new();
    public volatile AcceptOptions Policy = new() { PauseFailure = false };
    public string State { get; private set; } = "Disabled";
    public DateTimeOffset ArmedAt { get; private set; }
    public string Queue { get; private set; } = "";
    public int? Party { get; private set; }
    public string? Paused { get; private set; }
    string previous = "";

    public void Pause(string reason)
    {
        lock (sync)
        {
            Enabled = false;
            Paused = reason;
            State = reason;
        }
    }

    public void Context(string phase, string queue, int? party)
    {
        lock (sync)
        {
            Queue = queue;
            Party = party;
            if (enabled && previous == "ChampSelect" && phase == "Matchmaking" && Policy.PauseDodge)
                Pause("Paused after dodge");
            previous = phase;
            if (!enabled)
                return;
            var reason = Policy.Block(queue, party, ArmedAt, DateTimeOffset.UtcNow);
            if (reason == "Timer expired")
                Pause(reason);
            else
                State =
                    reason != "" ? reason
                    : phase == "ReadyCheck" && done ? "Answered"
                    : "Armed";
        }
    }

    bool Blocked() => Policy.Block(Queue, Party, ArmedAt, DateTimeOffset.UtcNow) != "";

    bool enabled,
        done,
        busy;
    int attempts;
    public bool Enabled
    {
        get
        {
            lock (sync)
                return enabled;
        }
        set
        {
            lock (sync)
            {
                if (value && !enabled)
                    ArmedAt = DateTimeOffset.UtcNow;
                if (value)
                    Paused = null;
                State = value ? "Armed" : "Disabled";
                enabled = value;
                if (!value)
                {
                    lifetime.Cancel();
                    lifetime.Dispose();
                    lifetime = new();
                }
            }
        }
    }

    public void Reset()
    {
        lock (sync)
        {
            done = false;
            attempts = 0;
        }
    }

    public async Task<string> Observe(
        string phase,
        Func<CancellationToken, Task<(string State, string Response)>> read,
        Func<CancellationToken, Task<bool>> accept,
        CancellationToken stop
    )
    {
        CancellationTokenSource linked;
        lock (sync)
        {
            if (phase != "ReadyCheck")
            {
                done = false;
                attempts = 0;
                return "";
            }
            if (!enabled || done || busy || Blocked())
                return "";
            busy = true;
            linked = CancellationTokenSource.CreateLinkedTokenSource(stop, lifetime.Token);
        }
        try
        {
            var (state, response) = await read(linked.Token);
            if (response is "Accepted" or "Declined")
            {
                done = true;
                return "";
            }
            if (state != "InProgress" || response != "None")
                return "Check the League client";
            Task<bool> post;
            lock (sync)
            {
                if (!enabled || linked.IsCancellationRequested || Blocked())
                    return "";
                if (attempts >= 3)
                    return "";
                attempts++;
                post = accept(linked.Token);
            }
            try
            {
                done = await post;
            }
            catch
            {
                if (Policy.PauseFailure && !linked.IsCancellationRequested)
                    Pause("Acceptance unconfirmed");
                throw;
            }
            if (done)
            {
                State = "Accepted";
                if (Policy.Once)
                    Pause("Next match accepted");
            }
            else if (Policy.PauseFailure)
                Pause("Acceptance failed");
            return done ? "Match accepted" : "Accept failed · check League";
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            return "";
        }
        finally
        {
            linked.Dispose();
            lock (sync)
                busy = false;
        }
    }
}

public sealed class League : IDisposable
{
    readonly HttpClient http;
    ClientWebSocket ws = new();
    public bool Streaming => ws.State == WebSocketState.Open;
    readonly string auth;
    readonly int port;
    readonly Channel<bool> wake = Channel.CreateBounded<bool>(1);
    public readonly string Identity;

    public static string? Discover()
    {
        foreach (var p in Process.GetProcessesByName("LeagueClient"))
        {
            using (p)
            {
                var exe = p.MainModule?.FileName;
                if (exe == null)
                    continue;
                var file = Path.Combine(Path.GetDirectoryName(exe)!, "lockfile");
                if (!File.Exists(file))
                    continue;
                using var stream = File.Open(
                    file,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete
                );
                using var reader = new StreamReader(stream);
                var line = reader.ReadToEnd().Trim();
                var a = line.Split(':');
                if (
                    a.Length == 5
                    && a[1] == p.Id.ToString()
                    && ushort.TryParse(a[2], out var port)
                    && port > 0
                    && a[3] != ""
                    && a[4] == "https"
                )
                    return line;
            }
        }
        return null;
    }

    public League(string line, HttpMessageHandler? transport = null)
    {
        Identity = line;
        var a = line.Split(':');
        port = int.Parse(a[2]);
        auth = Convert.ToBase64String(Encoding.UTF8.GetBytes("riot:" + a[3]));
        // The LCU uses a local certificate. Never follow redirects or send its token through a proxy.
        http = new(
            transport
                ?? new HttpClientHandler
                {
                    UseProxy = false,
                    AllowAutoRedirect = false,
                    ServerCertificateCustomValidationCallback = (r, cert, _, _) =>
                        r.RequestUri?.Host == "127.0.0.1" && cert != null,
                }
        )
        {
            BaseAddress = new($"https://127.0.0.1:{port}/"),
            Timeout = TimeSpan.FromSeconds(3),
        };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", auth);
    }

    readonly Dictionary<string, string> errors = new();
    public string[] Health => errors.Values.ToArray();

    public async Task<JsonNode?> Read(string path, CancellationToken ct)
    {
        string endpoint = System.Text.RegularExpressions.Regex.Replace(
            path.Split('?')[0],
            @"/[0-9]+(?=/|$)",
            "/{id}"
        );
        using var r = await http.GetAsync(path, ct);
        if (!r.IsSuccessStatusCode)
            errors[endpoint] = endpoint + "   HTTP " + (int)r.StatusCode;
        else
            errors.Remove(endpoint);
        if (r.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            throw new UnauthorizedAccessException();
        if (!r.IsSuccessStatusCode)
            return null;
        var s = await r.Content.ReadAsStringAsync(ct);
        return s.Length == 0 ? null : JsonNode.Parse(s);
    }

    public async Task<(string, string)> Check(CancellationToken ct)
    {
        var ready = await Read("lol-matchmaking/v1/ready-check", ct);
        return (ready?["state"]?.ToString() ?? "", ready?["playerResponse"]?.ToString() ?? "");
    }

    public async Task<bool> Accept(CancellationToken ct)
    {
        using var result = await http.PostAsync("lol-matchmaking/v1/ready-check/accept", null, ct);
        return result.IsSuccessStatusCode;
    }

    public async Task Watch(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await Subscribe(ct);
            if (ct.IsCancellationRequested)
                return;
            ws.Dispose();
            ws = new();
            try
            {
                await Task.Delay(5000, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    async Task Subscribe(CancellationToken ct)
    {
        try
        {
            ws.Options.Proxy = null;
            ws.Options.RemoteCertificateValidationCallback = (_, cert, _, _) => cert != null;
            ws.Options.SetRequestHeader("Authorization", "Basic " + auth);
            ws.Options.AddSubProtocol("wamp");
            await ws.ConnectAsync(new($"wss://127.0.0.1:{port}/"), ct);
            foreach (
                var topic in new[]
                {
                    "OnJsonApiEvent_lol-gameflow_v1_gameflow-phase",
                    "OnJsonApiEvent_lol-champ-select_v1_session",
                }
            )
                await ws.SendAsync(
                    Encoding.UTF8.GetBytes($"[5,\"{topic}\"]").AsMemory(),
                    WebSocketMessageType.Text,
                    true,
                    ct
                );
            var b = new byte[8192];
            while (ws.State == WebSocketState.Open)
            {
                var result = await ws.ReceiveAsync(b.AsMemory(), ct);
                if (result.EndOfMessage)
                    wake.Writer.TryWrite(true);
            }
        }
        catch (Exception)
        { /* Polling continues when the event stream is unavailable. */
        }
    }

    public async Task Wait(int ms, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ms);
        try
        {
            await wake.Reader.ReadAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
    }

    public void Dispose()
    {
        http.Dispose();
        ws.Dispose();
    }
}

public sealed class MonitorService(ReadyGate gate, Action<Frame, string> update) : BackgroundService
{
    public static Frame Decode(
        JsonNode session,
        JsonNode? draft,
        string account,
        JsonNode? pickable = null
    )
    {
        var data = session["gameData"];
        var queue = data?["queue"];
        var team = draft?["myTeam"] as JsonArray ?? new();
        var self = team.FirstOrDefault(x =>
            x?["cellId"]?.ToString() == draft?["localPlayerCellId"]?.ToString()
        );
        string Names(JsonArray list) =>
            string.Join(", ", list.Select(x => Catalog.Name(x?["championId"])).Where(n => n != ""));
        return new(
            session["phase"]?.ToString() ?? "Unknown",
            account,
            queue?["gameMode"]?.ToString() ?? "",
            queue?["id"]?.ToString() ?? "",
            self?["assignedPosition"]?.ToString() ?? "",
            Catalog.Name(self?["championId"]),
            Names(team),
            Names(draft?["benchChampions"] as JsonArray ?? new()),
            data?["gameId"]?.ToString() ?? "",
            Draft: DraftState.Parse(draft, self, pickable),
            Assignment: self?["roleAssignment"]?.ToString() ?? ""
        );
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var key = League.Discover();
                if (key == null)
                {
                    gate.Reset();
                    update(new(), "");
                    await Task.Delay(2000, stop);
                    continue;
                }
                using var api = new League(key);
                using var scope = CancellationTokenSource.CreateLinkedTokenSource(stop);
                var stream = api.Watch(scope.Token);
                string account = "",
                    rank = "",
                    previous = "",
                    result = "";
                int? points = null;
                var refresh = DateTime.MinValue;
                var gear = Inventory.Empty;
                string patch = "";
                int? party = null;
                string first = "",
                    second = "";
                JsonNode? available = null;
                var aux = DateTime.MinValue;
                var rankDue = DateTime.MinValue;
                string synced = "";
                async Task<JsonNode?> Optional(string path)
                {
                    using var t = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    t.CancelAfter(1250);
                    try
                    {
                        return await api.Read(path, t.Token);
                    }
                    catch (Exception) when (!stop.IsCancellationRequested)
                    {
                        return null;
                    }
                }
                try
                {
                    while (!stop.IsCancellationRequested && League.Discover() == key)
                    {
                        var session = await api.Read("lol-gameflow/v1/session", stop)
                            ?? throw new IOException();
                        var phase = session["phase"]?.ToString() ?? "Unknown";
                        var queue = session["gameData"]?["queue"]?["id"]?.ToString() ?? "";
                        if (
                            (
                                phase is "Lobby" or "Matchmaking"
                                || phase == "ReadyCheck" && gate.Policy.Party != "Any"
                            ) && (previous != phase || DateTime.UtcNow >= aux)
                        )
                        {
                            var lobby = await Optional("lol-lobby/v2/lobby");
                            party = (lobby?["members"] as JsonArray)?.Count;
                            if (lobby?["localMember"] is { } me)
                            {
                                first = me["firstPositionPreference"]?.ToString().ToUpperInvariant()
                                    ?? "";
                                second = me["secondPositionPreference"]
                                    ?.ToString()
                                    .ToUpperInvariant()
                                    ?? "";
                            }
                            aux = DateTime.UtcNow.AddSeconds(5);
                        }
                        gate.Context(phase, queue, party);
                        var note = await gate.Observe(phase, api.Check, api.Accept, stop);
                        var draft =
                            phase == "ChampSelect"
                                ? await api.Read("lol-champ-select/v1/session", stop)
                                : null;
                        if (phase != "ChampSelect")
                            available = null;
                        else if (previous != phase || DateTime.UtcNow >= aux)
                        {
                            available = await Optional("lol-champ-select/v1/pickable-champion-ids");
                            var pages = await Optional("lol-perks/v1/pages");
                            if (pages != null)
                                gear = Inventory.Parse(pages, null, patch) with
                                {
                                    Skins = gear.Skins,
                                };
                            aux = DateTime.UtcNow.AddSeconds(4);
                        }
                        var frame = Decode(session, draft, account, available);
                        if (
                            phase != "ReadyCheck"
                            && (
                                DateTime.UtcNow >= refresh
                                || phase == "Lobby" && previous != phase
                                || phase == "EndOfGame"
                                    && DateTime.UtcNow >= rankDue
                                    && result == ""
                                || phase == "EndOfGame" && previous != phase
                            )
                        )
                        {
                            refresh = DateTime.UtcNow.AddSeconds(30);
                            var user = await Optional("lol-summoner/v1/current-summoner");
                            var name = user?["gameName"]?.ToString();
                            if (name != null)
                            {
                                var nextAccount = name + "#" + user?["tagLine"];
                                if (account != "" && nextAccount != account)
                                {
                                    gear = Inventory.Empty;
                                    first = second = "";
                                    party = null;
                                    synced = "";
                                }
                                account = nextAccount;
                            }
                            if (name == null && phase == "Lobby")
                            {
                                account = "";
                                gear = Inventory.Empty;
                            }
                            if (patch == "")
                                patch = (await Optional("lol-patch/v1/game-version"))?.ToString()
                                    ?? "";
                            if (
                                user?["summonerId"] is { } sid
                                && long.TryParse(sid.ToString(), out var id)
                                && phase is ("Lobby" or "None" or "MainMenu")
                            )
                            {
                                var pages = await Optional("lol-perks/v1/pages");
                                var skins = await Optional(
                                    $"lol-champions/v1/inventories/{id}/skins-minimal"
                                );
                                gear = Inventory.Parse(pages, skins, patch);
                            }
                            rankDue = DateTime.UtcNow.AddSeconds(4);
                            var stats = await Optional("lol-ranked/v1/current-ranked-stats");
                            var solo = stats?["queueMap"]?["RANKED_SOLO_5x5"];
                            rank =
                                solo == null
                                    ? ""
                                    : $"{solo["tier"]} {solo["division"]} · {solo["leaguePoints"]} LP";
                            points = int.TryParse(solo?["leaguePoints"]?.ToString(), out var lp)
                                ? lp
                                : null;
                        }
                        GameDetails? detail = null;
                        if (phase != "EndOfGame")
                            result = "";
                        else if (result == "")
                        {
                            var stats = await api.Read("lol-end-of-game/v1/eog-stats-block", stop);
                            var player = stats?["localPlayer"];
                            detail = GameDetails.Decode(stats, player);
                            if (stats?["gameId"] is { } gid)
                                frame = frame with { Game = gid.ToString() };
                            var teams = stats?["teams"] as JsonArray;
                            var own = teams?.FirstOrDefault(t =>
                                player?["teamId"] != null
                                && t?["teamId"]?.ToString() == player["teamId"]?.ToString()
                            );
                            var win = player?["stats"]?["WIN"]?.ToString()
                                ?? player?["isWinningTeam"]?.ToString()
                                ?? own?["isWinningTeam"]?.ToString();
                            if (win is "1" or "0")
                                win = (win == "1").ToString();
                            if (bool.TryParse(win, out var victory))
                                result = victory ? "Win" : "Loss";
                        }
                        Entry[]? history = null;
                        if (
                            phase == "Lobby"
                            && account != ""
                            && (account != synced || previous == "EndOfGame")
                        )
                        {
                            try
                            {
                                history = History.Parse(
                                    await Optional(
                                        "lol-match-history/v1/products/lol/current-summoner/matches?begIndex=0&endIndex=19"
                                    ),
                                    account
                                );
                                synced = account;
                            }
                            catch (Exception) when (!stop.IsCancellationRequested)
                            {
                                history = null;
                            }
                        }
                        if (phase == "InProgress")
                            synced = "";
                        if (frame.Role != "" && first != "" && second != "")
                        {
                            var role = frame.Role.ToUpperInvariant();
                            frame = frame with
                            {
                                Assignment =
                                    first == role ? "Primary"
                                    : second == role ? "Secondary"
                                    : first == "FILL" || second == "FILL" ? "Fill"
                                    : "Autofill",
                            };
                        }
                        update(
                            frame with
                            {
                                Account = account,
                                Rank = rank,
                                Points = points,
                                Result = result,
                                Gear = gear,
                                PartySize = party,
                                Streaming = api.Streaming,
                                Stats = detail,
                                History = history,
                                EndpointHealth = api.Health,
                            },
                            note
                        );
                        previous = phase;
                        await api.Wait(
                            phase switch
                            {
                                "ReadyCheck" => 700,
                                "Matchmaking" or "ChampSelect" => 1500,
                                "InProgress" => 8000,
                                _ => 3000,
                            },
                            stop
                        );
                    }
                }
                finally
                {
                    scope.Cancel();
                    await stream;
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                update(new("Reconnecting"), "Client unavailable · " + e.GetType().Name);
                await Task.Delay(2000, stop);
            }
        }
    }
}
