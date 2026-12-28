using Avalonia.VisualTree;
using Avalonia.Controls;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Headless;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Recall;
using Xunit;

public class RecallTests
{
    readonly ReadyGate gate = new();
    int calls;

    Task<bool> Accept(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        calls++;
        return Task.FromResult(true);
    }

    static Task<(string, string)> Pending(CancellationToken ct) =>
        Task.FromResult(("InProgress", "None"));

    Task<string> Phase(string name) => gate.Observe(name, Pending, Accept, default);

    [Fact]
    public async Task DisabledByDefault()
    {
        await Phase("ReadyCheck");
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task OncePerReadyCheck()
    {
        gate.Enabled = true;
        await Phase("Matchmaking");
        await Phase("ReadyCheck");
        await Phase("ReadyCheck");
        gate.Enabled = false;
        gate.Enabled = true;
        await Phase("ReadyCheck");
        Assert.Equal(1, calls);
        await Phase("Matchmaking");
        await Phase("ReadyCheck");
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData("InProgress", "Accepted")]
    [InlineData("InProgress", "Declined")]
    [InlineData("Completed", "None")]
    [InlineData("", "")]
    public async Task SkipClosedAndAnswered(string state, string response)
    {
        gate.Enabled = true;
        await gate.Observe("ReadyCheck", _ => Task.FromResult((state, response)), Accept, default);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task ToggleDuringRead()
    {
        var pending = new TaskCompletionSource<(string, string)>();
        gate.Enabled = true;
        var first = gate.Observe("ReadyCheck", _ => pending.Task, Accept, default);
        await Phase("ReadyCheck");
        gate.Enabled = false;
        pending.SetResult(("InProgress", "None"));
        await first;
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task BoundedRetry()
    {
        gate.Enabled = true;
        for (int i = 0; i < 8; i++)
            await gate.Observe(
                "ReadyCheck",
                Pending,
                _ =>
                {
                    calls++;
                    return Task.FromResult(false);
                },
                default
            );
        Assert.Equal(3, calls);
    }

    [Fact]
    public void DecodeAnonymousDraft()
    {
        var s = JsonNode.Parse(
            """{"phase":"ChampSelect","gameData":{"queue":{"id":420,"gameMode":"CLASSIC"}}}"""
        );
        var draft = JsonNode.Parse(
            """{"localPlayerCellId":3,"myTeam":[{"cellId":3,"championId":222,"assignedPosition":"bottom"}],"benchChampions":[{"championId":51}]}"""
        );
        var f = MonitorService.Decode(s, draft, "me");
        Assert.Equal("Jinx", f.Champion);
        Assert.Equal("Caitlyn", f.Bench);
        var p = new Preferences();
        p.Profiles.Add(new("Bot", "me", "420", "BOTTOM"));
        Assert.Equal("Bot", p.Select(f).Name);
        Assert.Equal("Default", p.Select(f with { Account = "other" }).Name);
    }

    [Fact]
    public void Migration()
    {
        var p = Preferences.Legacy(
            "champName:Jinx,champBackupName:Caitlyn,spell1Name:Flash,autoAcceptOn:True"
        );
        Assert.Equal(2, p.Select(new()).Pool.Count);
        Assert.False(p.AutoAccept);
    }

    [Fact]
    public void SettingsRestore()
    {
        using var dir = new Temp();
        var store = new Store(dir.Path);
        var p = store.Open();
        p.Profiles.Add(new("a,b:c"));
        p.AutoAccept = true;
        store.Save(p);
        store.Save(p);
        File.WriteAllText(store.PathFor("settings.json"), "{");
        var fixedPrefs = store.Open();
        Assert.False(fixedPrefs.AutoAccept);
        Assert.Equal("a,b:c", fixedPrefs.Profiles.Last().Name);
    }

    [Fact]
    public void GameDedup()
    {
        using var db = new Journal(":memory:");
        var session = new Session(db);
        session.Apply(new("ChampSelect", Champion: "Jinx", Game: "1"));
        session.Apply(new("Matchmaking"));
        session.Apply(new("EndOfGame", Game: "2", Result: "Win"));
        session.Apply(new("EndOfGame", Game: "2", Result: "Win"));
        Assert.Equal(2, db.Read().Count);
        Assert.Equal("Dodge", db.Read().Last().Result);
    }

    [Theory]
    [InlineData("pt-BR")]
    [InlineData("zh-CN")]
    [InlineData("es-ES")]
    public void CompleteLanguagePack(string code)
    {
        JsonObject Load(string name) =>
            JsonNode
                .Parse(
                    File.ReadAllText(
                        Path.Combine(AppContext.BaseDirectory, "Locales", name + ".json")
                    )
                )!
                .AsObject();
        var localized = Load(code);
        foreach (var key in Load("en"))
            Assert.False(string.IsNullOrWhiteSpace(localized[key.Key]?.ToString()), key.Key);
        var game = Load(code + ".game");
        foreach (var id in Catalog.Heroes.Keys)
            Assert.NotNull(game["champion:" + id]);
        foreach (var id in Reference.Current.Spells.Keys)
            Assert.NotNull(game["summoner:" + id]);
        foreach (var effect in Reference.Current.Effects.Values)
            Assert.NotNull(game["augment:" + effect.Id]);
    }

    [Fact]
    public void RankedRolesKeepIndependentPicksSpellsPagesAndBans()
    {
        var p = new Profile("Ranked");
        p.For("BOTTOM", true).Add(new("Ashe", RuneId: 111, D: 4, F: 7));
        p.For("UTILITY", true).Add(new("Ashe", RuneId: 222, D: 3, F: 4));
        p.Assign("BOTTOM", 1, "Jinx");
        p.Assign("BOTTOM", 2, "Caitlyn");
        p.Assign("BOTTOM", 0, "Draven", true);
        p.Assign("BOTTOM", 1, "Samira", true);
        p.Assign("UTILITY", 0, "Blitzcrank", true);
        p.Assign("BOTTOM", 2, "Ashe");
        var saved = p.Copy();
        var adc = saved.Live("bottom");
        Assert.Equal(new[] { "Caitlyn", "Jinx", "Ashe" }, adc.Pool.Select(c => c.Champion));
        Assert.Equal((111L, 4, 7), (adc.Pool[2].RuneId, adc.Pool[2].D, adc.Pool[2].F));
        Assert.Equal("Draven → Samira", adc.Bans);
        var support = saved.Live("utility");
        var pick = Assert.Single(support.Pool);
        Assert.Equal((222L, 3, 4), (pick.RuneId, pick.D, pick.F));
        Assert.Equal("Blitzcrank", support.Bans);
    }

    [Fact]
    public void LegacyPoolKeepsExtrasAndSlotHoles()
    {
        var p = new Profile("Test");
        p.Pool.Add(new("Ashe"));
        p.RoleBans[""] = ["Zed"];
        p.Positions["MIDDLE"] = [new("Ahri"), new("Ahri", Variant: "Alt"),
            new("Lux"), new("Brand"), new("Vex")];
        Assert.Equal(new[] { "Ahri", "Lux", "Brand" }, p.Choices("MIDDLE"));
        p.Assign("MIDDLE", 1, "");
        Assert.Equal(new[] { "Ahri", "", "Brand" }, p.Copy().Choices("MIDDLE"));
        Assert.Equal(5, p.Positions["MIDDLE"].Count);
        Assert.Equal("Zed", p.Live("middle").Bans);
        p.Assign("JUNGLE", 0, "Lee Sin", true);
        Assert.Equal("Ashe", Assert.Single(p.Live("jungle").Pool).Champion);
        Assert.Equal("Lee Sin", p.Live("jungle").Bans);
    }

    [Fact]
    public void SpellVariantsCannotOccupyBothSlots()
    {
        Assert.False(SpellChoices.Allowed(4, 2202));
        Assert.False(SpellChoices.Allowed(74, 4));
        Assert.False(SpellChoices.Allowed(32, 39));
        Assert.True(SpellChoices.Allowed(0, 0));
        Assert.True(SpellChoices.Allowed(4, 14));
    }

    static void ExerciseSpells(Shell shell, Store store)
    {
        var ids = SpellChoices.Options(Reference.Current).ToArray();
        Assert.Equal(12, ids.Length);
        Assert.Equal(ids.Length, ids.Select(L.Spell).Distinct().Count());
        Assert.DoesNotContain(54, ids);
        Assert.DoesNotContain(74, ids);

        StackPanel Open(string key)
        {
            var slot = shell.GetVisualDescendants().OfType<Button>()
                .Single(b => b.Name == "Spell" + key + "0");
            Assert.True(slot.IsEnabled);
            slot.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            shell.UpdateLayout();
            var flyout = Assert.IsType<Flyout>(
                Avalonia.Controls.Primitives.FlyoutBase.GetAttachedFlyout(slot)
            );
            return Assert.IsType<StackPanel>(flyout.Content);
        }

        static Button Find(StackPanel panel, int id) =>
            panel.Children.OfType<Grid>().SelectMany(row => row.Children)
                .OfType<Button>().Single(b => Equals(b.Tag, id));

        static void Click(Button b) =>
            b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

        var d = Open("D");
        Click(Find(d, 4));
        var f = Open("F");
        Assert.False(Find(f, 4).IsEnabled);
        Click(Find(f, 2201));
        var saved = store.Open().Profiles.First().Live("TOP").Pool.First();
        Assert.Equal((4, 2201), (saved.D, saved.F));
        Click(Assert.IsType<Button>(Open("F").Children.Last()));
        Assert.Equal(0, store.Open().Profiles.First().Live("TOP").Pool.First().F);
    }

    [Fact]
    public void AllScreens()
    {
        AppBuilder
            .Configure<App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions())
            .SetupWithoutStarting();
        using var dir = new Temp();
        var store = new Store(dir.Path);
        var settings = new Preferences();
        settings.Profiles.First().Assign("TOP", 0, "Ahri");
        store.Save(settings);
        var shell = new Shell(store);
        shell.Show();
        shell.Toggle();
        Assert.True(shell.Gate.Enabled);
        foreach (var locale in new[] { "pt-BR", "es-ES", "zh-CN", "en" })
        {
            shell.SetLanguage(locale);
            Assert.Equal(locale, store.Open().Language);
            Assert.True(shell.Gate.Enabled);
            if (locale == "zh-CN")
            {
                Assert.Equal("暴走萝莉", L.Hero("Jinx"));
                Assert.Equal("闪现", L.Spell(4));
                Assert.Equal("暴走萝莉 · 在备选区", L.Event("Jinx is on the bench"));
                Assert.Equal(222, Reference.Id("Jinx"));
            }
            if (locale == "es-ES")
                Assert.Equal("Destello", L.Spell(4));
            foreach (
                var name in new[]
                {
                    "Profiles",
                    "Ready checks",
                    "Live draft",
                    "Diagnostics",
                    "Tier list",
                    "Champion pool",
                    "Mayhem",
                    "Statistics",
                    "Notifications",
                    "Stream & settings",
                    "Overview",
                }
            )
            {
                shell.Navigate(name);
                shell.UpdateLayout();
                if (name == "Champion pool")
                    ExerciseSpells(shell, store);
            }
        }
        shell.Refresh(new("ChampSelect", Account: "private#123", Bench: "Jinx"), "");
        Assert.DoesNotContain("private", File.ReadAllText(store.PathFor("status.js")));
        shell.Cleanup();
        shell.Close();
    }

    class Fake : HttpMessageHandler
    {
        public readonly List<string> Requests = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            Assert.Equal("127.0.0.1", request.RequestUri.Host);
            Assert.Equal("Basic", request.Headers.Authorization.Scheme);
            Requests.Add(request.Method + " " + request.RequestUri.AbsolutePath);
            var body =
                request.Method == HttpMethod.Get
                    ? """{"state":"InProgress","playerResponse":"None"}"""
                    : "";
            return Task.FromResult(
                new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(body),
                }
            );
        }
    }

    [Fact]
    public async Task ReadyRequestSequence()
    {
        var transport = new Fake();
        using var client = new League("LeagueClient:12:1234:fake:https", transport);
        gate.Enabled = true;
        for (int i = 0; i < 3; i++)
            await gate.Observe("ReadyCheck", client.Check, client.Accept, default);
        Assert.Equal(
            new[]
            {
                "GET /lol-matchmaking/v1/ready-check",
                "POST /lol-matchmaking/v1/ready-check/accept",
            },
            transport.Requests
        );
        gate.Reset();
        await gate.Observe("ReadyCheck", client.Check, client.Accept, default);
        Assert.Equal(4, transport.Requests.Count);
    }

    [Fact]
    public async Task HostStartsAndStops()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new());
        builder.Services.AddSingleton(gate);
        builder.Services.AddSingleton<Action<Frame, string>>((_, _) => { });
        builder.Services.AddHostedService<MonitorService>();
        using var host = builder.Build();
        await host.StartAsync();
        await host.StopAsync(TimeSpan.FromSeconds(5));
    }

    class Temp : IDisposable
    {
        public string Path = Directory.CreateTempSubdirectory().FullName;

        public void Dispose() => Directory.Delete(Path, true);
    }
}
