using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Recall;
using Xunit;

namespace RecallTestsV2;

public class DesktopTests
{
    [Fact]
    public void OldSettingsRemainUsable()
    {
        var old = Preferences.Parse(
            """{"SchemaVersion":1,"Active":"ranked","Profiles":[{"Name":"ranked","Queue":"420","Pool":[{"Champion":"Jinx","Build":"crit"}]}]}"""
        );
        var p = old.Select(new(Queue: "420"));
        Assert.Equal(2, old.SchemaVersion);
        Assert.Equal("crit", p.Live("BOTTOM").Pool.Single().Build);
        p.For("utility", true).Add(new("Thresh"));
        var copy = p.Copy();
        copy.For("UTILITY", true).Clear();
        Assert.Equal("Thresh", p.Live("UTILITY").Pool.Single().Champion);
        Assert.Equal("Jinx", copy.Live("UTILITY").Pool.Single().Champion);
    }

    [Fact]
    public void PresetsKeepRoleAndProfileIsolation()
    {
        var settings = new Preferences { Rules = new(["420"], "Solo", true, 30, true, true) };
        var p = new Profile("My ranked", "Player#123", "420");
        settings.Profiles.Add(p);
        p.Positions["BOTTOM"] =
        [
            new("Jinx", Variant: "Crit", Items: [3031]),
            new("Jinx", Variant: "Speed"),
        ];
        p.RoleBans["BOTTOM"] = ["Ashe", "Draven"];
        var typed = Preferences.Parse(JsonSerializer.Serialize(settings));
        var f = new Frame(Account: "Player#123", Queue: "420", Role: "bottom");
        var result = typed.Select(f).Live(f.Role);
        Assert.Equal("Crit", result.Pool.Single().Variant);
        Assert.Equal(3031, result.Pool.Single().Items.Single());
        Assert.Equal("Ashe → Draven", result.Bans);
        Assert.True(typed.Rules.Once);
        Assert.Equal("Solo", typed.Rules.Party);
        Assert.Equal("Default", typed.Select(f with { Account = "other" }).Name);
        p.Positions["BOTTOM"].Add(new("Jinx", Variant: "CRIT"));
        Assert.Throws<InvalidDataException>(() =>
            Preferences.Parse(JsonSerializer.Serialize(settings))
        );
    }

    [Theory]
    [InlineData("Solo", 1, "420", true)]
    [InlineData("Solo", 2, "420", false)]
    [InlineData("Party", null, "420", false)]
    [InlineData("Party", 2, "420", true)]
    [InlineData("Any", 3, "450", false)]
    [InlineData("Any", null, "", false)]
    public async Task FiltersBeforeAnyRequest(string party, int? size, string queue, bool allowed)
    {
        var gate = new ReadyGate { Policy = new(["420"], party, true), Enabled = true };
        gate.Context("ReadyCheck", queue, size);
        int calls = 0;
        await gate.Observe(
            "ReadyCheck",
            t =>
            {
                calls++;
                return Task.FromResult(("InProgress", "None"));
            },
            t =>
            {
                calls++;
                return Task.FromResult(true);
            },
            default
        );
        Assert.Equal(allowed ? 2 : 0, calls);
        Assert.Equal(!allowed, gate.Enabled);
    }

    [Fact]
    public async Task FailureAndDodgePause()
    {
        var g = new ReadyGate { Policy = new([], PauseDodge: true), Enabled = true };
        g.Context("ChampSelect", "420", 1);
        g.Context("Matchmaking", "420", 1);
        Assert.False(g.Enabled);
        g.Enabled = true;
        await g.Observe(
            "ReadyCheck",
            t => Task.FromResult(("InProgress", "None")),
            t => Task.FromResult(false),
            default
        );
        Assert.False(g.Enabled);
        Assert.Contains("failed", g.Paused);
        Assert.Equal(
            "Timer expired",
            new AcceptOptions([], Minutes: 2).Block(
                "",
                null,
                DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch.AddMinutes(2)
            )
        );
    }

    [Fact]
    public void DraftReplay()
    {
        var frame = MonitorService.Decode(
            JsonNode.Parse("""{"phase":"ChampSelect","gameData":{"queue":{"id":420}}}"""),
            JsonNode.Parse(
                """
                {"localPlayerCellId":2,"myTeam":[{"cellId":2,"assignedPosition":"bottom","spell1Id":4,"spell2Id":21},{"cellId":1,"championPickIntent":22}],
                 "theirTeam":[{"championId":51}],"timer":{"adjustedTimeLeftInPhase":12700},
                 "bans":{"myTeamBans":[119]},"actions":[[{"type":"pick","actorCellId":2,"isInProgress":true}]]}
                """
            ),
            "test",
            JsonNode.Parse("[222]")
        );
        var d = frame.Draft;
        Assert.Equal("pick", d.Action);
        Assert.Equal(12, d.Seconds);
        Assert.Equal(1, d.Order);
        Assert.Equal("Available", d.Availability("Jinx"));
        Assert.Equal("Ally hovering", d.Availability("Ashe"));
        Assert.Equal("Banned", d.Availability("Draven"));
        Assert.Equal("Enemy pick", d.Availability("Caitlyn"));
        Assert.Equal("Unavailable", d.Availability("Lux"));
    }

    [Fact]
    public void InventorySkipsUnowned()
    {
        var gear = Inventory.Parse(
            JsonNode.Parse("""[{"id":123,"name":"Crit","current":true}]"""),
            JsonNode.Parse(
                """[{"id":222001,"ownership":{"owned":true}},{"id":222002,"ownership":{"owned":false}}]"""
            ),
            "16.24"
        );
        Assert.Equal(123, gear.Current);
        Assert.Equal(222001, gear.Skins.Single());
        Assert.Equal("Flash", Reference.Current.Spell(4));
        Assert.True(Reference.Current.Effects.Count >= 200);
    }

    [Fact]
    public void MigrateOnceAndIsolate()
    {
        var path = Path.GetTempFileName();
        try
        {
            using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                db.Open();
                using var cmd = db.CreateCommand();
                cmd.CommandText =
                    "CREATE TABLE games(id TEXT PRIMARY KEY,payload TEXT);INSERT INTO games VALUES('A',$v)";
                cmd.Parameters.AddWithValue(
                    "$v",
                    JsonSerializer.Serialize(
                        new Entry("A", DateTime.Now, "ARAM", "Ashe", "Win", 2, 3, 4, 5)
                    )
                );
                cmd.ExecuteNonQuery();
            }
            using (var journal = new Journal(path))
            {
                var original = journal.Read().Single();
                Assert.Equal("", original.Account);
                Assert.Equal(4, original.Lp);
                Assert.True(
                    journal.Add(
                        original with
                        {
                            Account = "test",
                            Stats = new(Items: [3031], Augments: ["Tap Dancer"]),
                        }
                    )
                );
            }
            using var reopened = new Journal(path);
            Assert.Equal(2, reopened.Read().Count);
            Assert.Equal(
                "Tap Dancer",
                reopened.Read().First(x => x.Account == "test").Stats.Augments.Single()
            );
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReconcileOwnResults()
    {
        var node = JsonNode.Parse(
            """
            {"games":{"games":[{"gameCreation":1700000000000,"gameId":7,"gameDuration":1200,"participants":[{"championId":222,"stats":{"win":true,"kills":8,"item0":3031}}]},{"gameId":8,"gameCreation":1700000000000,"participants":[{},{}]}]}}
            """
        );
        var games = History.Parse(node, "self");
        Assert.Single(games);
        using var db = new Journal(":memory:");
        var session = new Session(db);
        session.Apply(new("Lobby", Account: "other"));
        session.Sync(games);
        Assert.Empty(session.Rows);
        session.Apply(new("Lobby", Account: "self"));
        session.Sync(games);
        session.Sync(games);
        Assert.Equal(8, session.Rows.Single().Stats.Kills);
        Assert.Equal(16, Session.Delta("GOLD I", 90, "PLATINUM IV", 6));
        Assert.Null(Session.Delta("GOLD I", 90, "DIAMOND I", 6));
    }

    [Fact]
    public void TimedSettingsNeverRearmOnRestart()
    {
        var p = new Preferences { AutoAccept = true, Rules = new(["420"], Once: true) };
        Assert.False(Preferences.Parse(JsonSerializer.Serialize(p)).AutoAccept);
        p.Rules = new([], Minutes: 30);
        Assert.False(Preferences.Parse(JsonSerializer.Serialize(p)).AutoAccept);
    }

    [Fact]
    public void MalformedRolesRejected()
    {
        Assert.Throws<InvalidDataException>(() =>
            Preferences.Parse("""{"Profiles":[{"Name":"Default","Positions":{"BOTTOM":null}}]}""")
        );
    }
}
