using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Recall;

public partial class Shell
{
    StackPanel? draftPanel;
    TextBlock? countdown,
        health,
        compact;
    Window? widget;
    string lastDraft = "",
        dataStatus = "Bundled or cached data";
    DateTime lastSeen,
        checkedAt;
    bool warned;

    void ReadySettings()
    {
        var r = prefs.Rules;
        var minutes = Input(L.T("Minutes"), r.Minutes.ToString(), 90);
        var party = Choice(["Any", "Solo", "Party"], r.Party);
        var queues = Modes
            .Names.Where(x => int.TryParse(x.Key, out _))
            .Select(x =>
                (
                    x.Key,
                    Box: new CheckBox
                    {
                        Content = L.T(x.Value),
                        IsChecked = r.Queues.Contains(x.Key),
                    }
                )
            )
            .ToArray();
        var once = new CheckBox { Content = L.T("Accept next match only"), IsChecked = r.Once };
        var dodge = new CheckBox
        {
            Content = L.T("Pause after a draft returns to matchmaking"),
            IsChecked = r.PauseDodge,
        };
        var fail = new CheckBox
        {
            Content = L.T("Pause if the acceptance fails"),
            IsChecked = r.PauseFailure,
        };
        Add(
            Fold(
                "Allowed queues",
                Text(
                    L.T(
                        "Leave every box clear for all queues. Unknown queues are skipped when a filter is set."
                    )
                ),
                Row(queues.Select(x => x.Box).ToArray())
            ),
            Card(
                Row(
                    Col(Text(L.T("Party size")), party),
                    Col(Text(L.T("Expiry in minutes · 0 means unlimited")), minutes)
                ),
                once,
                dodge,
                fail,
                Text(
                    L.T(
                        "Solo and Party filters require a confirmed party size. Saving restarts the timer if armed."
                    ),
                    13
                ),
                Row(Btn(L.T("Save rules"), () =>
                    {
                        if (!int.TryParse(Val(minutes), out var m) || m < 0 || m > 1440)
                        {
                            notice.Text = L.T("Choose 0–1440 minutes");
                            return;
                        }
                        bool rearm = Gate.Enabled;
                        Gate.Enabled = false;
                        Gate.Policy = prefs.Rules = new(
                            queues.Where(x => x.Box.IsChecked == true).Select(x => x.Key).ToArray(),
                            Chosen(party),
                            once.IsChecked == true,
                            m,
                            dodge.IsChecked == true,
                            fail.IsChecked == true
                        );
                        Gate.Enabled = rearm;
                        Save();
                    }), Btn(L.T("Pause now"), Emergency))
            ),
            Check(L.T("Open Live draft automatically from Overview"), prefs.AutoDraft, x =>
                prefs.AutoDraft = x
            ),
            Text(L.T("Auto-accept is global. Use the sidebar to arm it again after a pause."))
        );
    }

    public void Emergency()
    {
        Gate.Pause("Paused manually");
        auto.IsChecked = false;
        notice.Text = L.T("Auto-accept paused");
    }

    void DraftView()
    {
        countdown = Text("", 24);
        draftPanel = Col();
        Add(countdown, draftPanel);
        lastDraft = "";
        RenderDraft();
    }

    void RenderDraft()
    {
        if (section != "Live draft" || draftPanel == null || countdown == null)
            return;
        var f = session.Current;
        var d = f.Draft;
        countdown.Text =
            d == null
                ? L.T("Waiting for champion select")
                : $"{L.T(d.Action)}    /    {d.Remaining}s    ·    {L.Role(f.Role)}    ·    {L.T("Pick order")} {(d.Order == 0 ? "—" : d.Order)}";
        var p = prefs.Select(f).Live(f.Role);
        var key = System.Text.Json.JsonSerializer.Serialize(
            new
            {
                d?.Allies,
                d?.Enemies,
                d?.Banned,
                d?.Hovered,
                d?.Pickable,
                d?.D,
                d?.F,
                d?.Skin,
                f.Champion,
                f.Bench,
                f.Gear?.Current,
                p.Name,
                f.Role,
            }
        );
        if (key == lastDraft)
            return;
        lastDraft = key;
        draftPanel.Children.Clear();
        if (d == null)
            return;
        Control Team(string name, string[] names) =>
            Card(
                Text(L.T(name), 14),
                Row(names.Select(n => Col(Art(Face(n), 50), Text(L.Hero(n), 13))).ToArray())
            );
        draftPanel.Children.Add(Team("Allies", d.Allies));
        draftPanel.Children.Add(Team("Revealed opponents", d.Enemies));
        draftPanel.Children.Add(
            Card(
                Text(L.T("Banned   /   ") + Ordered(d.Banned.Select(L.Hero).ToArray())),
                Text(L.T("Your ban order   /   ") + L.Team(p.Bans))
            )
        );
        var pool = Col(Text(L.T("Pool   /   ") + (prefs.Streamer ? L.T("Private") : p.Name), 18));
        foreach (var x in p.Pool)
        {
            var state = d.Availability(x.Champion);
            var label = Text(L.T(state));
            if (state == "Available")
                label.Foreground = mint;
            pool.Children.Add(Row(Art(Face(x.Champion), 32), Text(L.Hero(x.Champion)), label));
        }
        draftPanel.Children.Add(pool);
        if (p.Pool.FirstOrDefault(c => c.Champion == f.Champion) is { } c)
        {
            string Match(long wanted, long actual) =>
                wanted == 0 ? L.T("No preference")
                : actual <= 0 ? L.T("Unknown")
                : actual == wanted ? L.T("Matches")
                : L.T("Review");
            var data = Reference.Current;
            draftPanel.Children.Insert(
                0,
                Card(
                    Text(L.Hero(c.Champion) + "   /   " + c.Variant, 19),
                    Text(c.Conditions),
                    Text(
                        $"{L.T("Rune page")}   {c.Runes}   ·   {Match(c.RuneId, f.Gear?.Current ?? 0)}"
                    ),
                    Text(
                        $"D   {L.Spell(c.D)}   ·   {Match(c.D, d.D)}      F   {L.Spell(c.F)}   ·   {Match(c.F, d.F)}"
                    ),
                    Text(
                        $"{L.T("Skin")}   {L.Game("skin", c.SkinId, c.Skin)}   ·   {Match(c.SkinId, d.Skin)}"
                    ),
                    Text(Ordered((c.Items ?? []).Select(L.Item).ToArray())),
                    Text(c.Build)
                )
            );
        }
        draftPanel.Children.Add(Text(L.T("Bench    ") + L.Team(f.Bench)));
        if (f.Champion != "")
            draftPanel.Children.Add(Text(L.T("Selected   ·   ") + L.Hero(f.Champion)));
    }

    void TierList()
    {
        var pool = Editing.For(editRole, true);
        Add(
            Text(L.T("Editing   /   ") + Editing.Name),
            RoleTabs(),
            Text(
                L.T(
                    "Drag a portrait onto a tier, or choose a letter. Changes apply to every variant of that champion in this tab."
                ),
                13
            )
        );
        var filter = Input(L.T("Filter champions"));
        var area = Col();
        Add(filter, area);
        void DrawTiers()
        {
            area.Children.Clear();
            var tiers = new[] { "S+", "S", "A", "B", "C", "D", "Unrated" };
            foreach (var grade in tiers)
            {
                var row = Row();
                var card = Card(Text(L.T(grade), 16), row);
                area.Children.Add(card);
                foreach (
                    var hero in Catalog
                        .Heroes.Values.Select(v => v[0])
                        .Where(n =>
                            (n + " " + L.Hero(n)).Contains(
                                Val(filter),
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        .Order()
                )
                {
                    var entry = pool.FirstOrDefault(x => x.Champion == hero);
                    if (
                        (entry != null && tiers.Contains(entry.Tier) ? entry.Tier : "Unrated")
                        != grade
                    )
                        continue;
                    void Rate(string g)
                    {
                        if (g == grade)
                            return;
                        if (entry == null)
                            pool.Add(new(hero, Tier: g, ChampionId: Reference.Id(hero)));
                        else
                            for (int i = 0; i < pool.Count; i++)
                                if (pool[i].Champion == hero)
                                    pool[i] = pool[i] with { Tier = g };
                        Save();
                        DrawTiers();
                    }
                    var img = Art(Face(hero), 45);
                    var choice = Choice(tiers, grade, 92);
                    choice.SelectionChanged += (_, _) =>
                    {
                        if (choice.SelectedItem is string v)
                            Rate(v);
                    };
                    img.PointerPressed += (_, e) => e.Pointer.Capture(img);
                    img.PointerReleased += (_, e) =>
                    {
                        var pt = e.GetPosition(area);
                        e.Pointer.Capture(null);
                        int index = area.Children.ToList().FindIndex(x => x.Bounds.Contains(pt));
                        if (index >= 0)
                            Rate(tiers[index]);
                    };
                    row.Children.Add(Col(img, Text(L.Hero(hero), 12), choice));
                }
            }
        }
        filter.TextChanged += (_, _) => DrawTiers();
        DrawTiers();
    }

    bool updating;

    async void RefreshCatalog()
    {
        if (updating)
            return;
        updating = true;
        checkedAt = DateTime.UtcNow;
        dataStatus = "Checking patch";
        try
        {
            dataStatus = await Reference.Update(store, session.Current.Gear?.Patch ?? "");
        }
        catch (Exception e)
        {
            dataStatus = "Update unavailable · " + e.GetType().Name;
        }
        finally
        {
            updating = false;
        }
    }

    void Diagnostics()
    {
        health = Text("");
        Add(
            Card(health),
            Row(
                Btn(L.T("Refresh game data"), RefreshCatalog),
                Btn(L.T("Open data folder"), () =>
                    System.Diagnostics.Process.Start(
                        new System.Diagnostics.ProcessStartInfo(store.PathFor(""))
                        {
                            UseShellExecute = true,
                        }
                    )
                )
            ),
            Check(L.T("Check for game data updates when connected"), prefs.RefreshData, b =>
                prefs.RefreshData = b
            ),
            Text(L.T("Restore settings   /   recall will disarm and restart on next launch"), 17)
        );
        var backups = store.PathFor("backups");
        if (Directory.Exists(backups))
            foreach (var file in Directory.GetFiles(backups, "*.json").OrderDescending())
            {
                Add(Btn(L.T("Restore ") + Path.GetFileNameWithoutExtension(file), () =>
                    {
                        var restored = Preferences.Parse(File.ReadAllText(file));
                        restored.AutoAccept = false;
                        Emergency();
                        store.Save(restored);
                        if (
                            Avalonia.Application.Current?.ApplicationLifetime
                            is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop
                        )
                        {
                            restoring = true;
                            desktop.Shutdown();
                        }
                    }));
            }
        TickDesktop();
    }

    readonly Queue<string> recentErrors = new();

    void LogHealth(Frame f, string? failure = null)
    {
        var path = store.PathFor("diagnostics.log");
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length > 512000)
                File.Move(path, path + ".1", true);
            string line = System.Text.Json.JsonSerializer.Serialize(
                new
                {
                    time = DateTime.UtcNow,
                    phase = f.Phase,
                    stream = f.Streaming,
                    queue = f.Queue,
                    role = f.Role,
                    errors = f.EndpointHealth,
                    exception = failure,
                }
            );
            File.AppendAllText(path, line + Environment.NewLine);
            if (failure != null || f.EndpointHealth?.Length > 0)
            {
                recentErrors.Enqueue(
                    DateTime.Now.ToShortTimeString()
                        + "  "
                        + (failure ?? string.Join(" · ", f.EndpointHealth ?? []))
                );
                if (recentErrors.Count > 5)
                    recentErrors.Dequeue();
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    bool restoring;

    void OnUpdate(Frame prev, Frame f, List<string> events)
    {
        if (
            prev.Phase != f.Phase
            || !Enumerable.SequenceEqual(prev.EndpointHealth ?? [], f.EndpointHealth ?? [])
        )
            LogHealth(f);
        if (prev.Account != f.Account)
        {
            accountView = f.Account;
            if (section == "Statistics")
                Navigate(section);
        }
        if (f.History is { Length: > 0 })
        {
            session.Sync(f.History);
            if (section == "Statistics")
                Navigate(section);
        }
        if (Gate.Paused != null && auto.IsChecked == true)
        {
            auto.IsChecked = false;
            notice.Text = L.T(Gate.Paused);
        }
        if (f.Account != "" && !prefs.Accounts.Contains(f.Account) && !prefs.Streamer)
        {
            prefs.Accounts.Add(f.Account);
            Save();
        }
        if (f.Phase is not ("Waiting for League" or "Reconnecting"))
        {
            lastSeen = DateTime.Now;
            if (
                prefs.RefreshData
                && f.Gear?.Patch is { Length: > 0 }
                && DateTime.UtcNow - checkedAt > TimeSpan.FromHours(6)
            )
                RefreshCatalog();
        }
        if (
            prev.Phase == "Waiting for League"
            && f.Phase != "Waiting for League"
            && prefs.ShowWithLeague
        )
        {
            Show();
            WindowState = WindowState.Normal;
        }
        if (
            f.Phase == "Waiting for League"
            && prev.Phase != f.Phase
            && lastSeen != default
            && prefs.QuitWithLeague
        )
            DispatcherTimer.RunOnce(
                () =>
                {
                    if (
                        session.Current.Phase == "Waiting for League"
                        && prefs.QuitWithLeague
                        && Avalonia.Application.Current?.ApplicationLifetime
                            is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime app
                    )
                        app.Shutdown();
                },
                TimeSpan.FromSeconds(12)
            );
        if (
            f.Phase is ("Reconnecting" or "Waiting for League")
            && prev.Phase != f.Phase
            && lastSeen != default
        )
            events.Add("Client disconnected");
        if (
            f.Phase == "ChampSelect"
            && prev.Phase != f.Phase
            && prefs.AutoDraft
            && section == "Overview"
        )
            Navigate("Live draft");
        if (
            prev.Phase == "ChampSelect"
            && f.Phase != "ChampSelect"
            && section == "Live draft"
            && prefs.AutoDraft
        )
            Navigate("Overview");
        if (f.Draft?.Action != prev.Draft?.Action)
        {
            warned = false;
            if (f.Draft?.Action is "pick" or "ban")
                events.Add("Your turn to " + f.Draft.Action);
        }
        RenderDraft();
    }

    void TickDesktop()
    {
        var f = session.Current;
        var d = f.Draft;
        if (
            Gate.Enabled
            && prefs.Rules.Minutes > 0
            && DateTimeOffset.UtcNow >= Gate.ArmedAt.AddMinutes(prefs.Rules.Minutes)
        )
        {
            Gate.Pause("Timer expired");
            auto.IsChecked = false;
        }
        if (d != null && !warned && d.Action is ("pick" or "ban") && d.Remaining is > 0 and <= 10)
        {
            warned = true;
            if (prefs.Select(f).Alerts)
                Notify("Ten seconds remaining · " + d.Action);
        }
        RenderDraft();
        if (health != null && section == "Diagnostics")
        {
            var p = prefs.Select(f);
            health.Text =
                $"{L.T("Connection")}    {L.T(f.Phase)}  ·  {(f.Streaming ? "WebSocket" : L.T("Polling"))}\n{L.T("Last session response")}    {(lastSeen == default ? "—" : lastSeen.ToLongTimeString())}\n{L.T("Queue")}   {f.Queue}  ·  {L.T(f.Mode)}  /  {L.Role(f.Role)}   ·   {L.T("Party")} {f.PartySize?.ToString() ?? L.T("unknown")}\n{L.T("Live profile")}    {(prefs.Streamer ? L.T("Hidden") : p.Name)}  ·  {L.T("account filter")} {p.Account != ""}  /  {L.T("queue")} {p.Queue}  /  {L.T("role")} {L.Role(p.Role)}\n{L.T("Client patch")}   {f.Gear?.Patch}    ·    {L.T("Catalogue")}   {Reference.Current.Version}\n{L.Event(dataStatus)}\n{notice.Text}\n{L.T("Recent issues")}\n{string.Join("\n", recentErrors)}";
        }
        if (compact != null)
            compact.Text =
                $"{status.Text}    {session.Elapsed}s\n{L.Role(f.Role)}    {L.T(d?.Action)}   {(d != null ? d.Remaining + "s" : "")}";
    }
}
