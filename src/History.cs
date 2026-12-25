using System.Text.Json.Nodes;
using Avalonia.Controls;

namespace Recall;

public static class History
{
    public static Entry[] Parse(JsonNode? root, string account)
    {
        if (root == null || account == "")
            return [];
        var result = new List<Entry>();
        foreach (var game in (root["games"]?["games"]).List())
        {
            // Only the current-summoner projection has an unambiguous one-player payload.
            var players = game["participants"] as JsonArray;
            if (
                players?.Count != 1
                || players[0] is not { } player
                || player["stats"] is not { } stats
            )
                continue;
            if (
                !long.TryParse(game["gameCreation"]?.ToString(), out long unix)
                || unix < 1000000000000
                || unix > 4102444800000
            )
                continue;
            var id = game["gameId"]?.ToString();
            if (string.IsNullOrEmpty(id) || id == "0" || stats["win"] == null)
                continue;
            var gear = Enumerable
                .Range(0, 7)
                .Select(i => stats["item" + i].Num())
                .Where(n => n > 0)
                .ToArray();
            var detail = GameDetails.Decode(game, player)! with
            {
                Seconds = game["gameDuration"].Num(),
                Items = gear,
                Spells =
                    Reference.Current.Spell(player["spell1Id"].Num())
                    + " / "
                    + Reference.Current.Spell(player["spell2Id"].Num()),
                Runes = stats["perk0"]?.ToString() ?? "",
            };
            result.Add(
                new(
                    id,
                    DateTimeOffset.FromUnixTimeMilliseconds(unix).LocalDateTime,
                    game["gameMode"]?.ToString() ?? "",
                    Catalog.Name(player["championId"]),
                    stats["win"].Yes() ? "Win" : "Loss",
                    0,
                    0,
                    null,
                    -1,
                    account,
                    player["timeline"]?["lane"]?.ToString() ?? "",
                    game["queueId"]?.ToString() ?? "",
                    detail
                )
            );
        }
        return result.ToArray();
    }
}

public partial class Shell
{
    string? accountView;

    void Insights(List<Entry> games)
    {
        var data = Reference.Current;
        var timed = games.Where(x => x.Queue > 0).ToList();
        var assigned = games.Where(x => x.Assignment != "").ToList();
        var observed = games
            .Where(x => x.Priority is { Length: > 0 } && x.Available is { Length: > 0 })
            .ToList();
        var coverage =
            observed.Count == 0
                ? L.T("Waiting for confirmed pickable lists")
                : string.Join(
                    "   ·   ",
                    Enumerable
                        .Range(1, 3)
                        .Select(i =>
                            $"Top {i}   {observed.Count(x => x.Priority!.Take(i).Intersect(x.Available!).Any())}/{observed.Count}"
                        )
                );
        var bans = games
            .SelectMany(x => x.Bans ?? [])
            .GroupBy(x => x)
            .OrderByDescending(g => g.Count())
            .Take(6);
        var recent = session.Recent.Where(x => x.Lp != null).ToList();
        Add(
            Card(
                Text(L.T("Draft coverage"), 18),
                Text(coverage),
                Text(
                    L.T("Frequent bans   ")
                        + string.Join(" · ", bans.Select(g => L.Hero(g.Key) + " ×" + g.Count()))
                ),
                Text(
                    L.T("Queue by mode   ")
                        + string.Join(
                            " · ",
                            timed
                                .GroupBy(x => x.QueueId)
                                .Select(g =>
                                    L.T(Modes.Label(g.Key))
                                    + " "
                                    + g.Average(x => x.Queue).ToString("0")
                                    + "s"
                                )
                        )
                ),
                Text(
                    assigned.Count == 0
                        ? L.T("Assignment type unavailable")
                        : string.Join(
                            " · ",
                            assigned
                                .GroupBy(x => x.Assignment)
                                .Select(g => L.T(g.Key) + " " + g.Count() + "/" + assigned.Count)
                        )
                ),
                Text(
                    recent.Count == 0 || accountView != session.Current.Account
                        ? L.T("Session LP/hour unavailable")
                        : $"{L.T("LP/hour since launch")}   {recent.Sum(x => x.Lp) / Math.Max(.0167, (DateTime.Now - session.Start).TotalHours):0.0}"
                )
            )
        );
        var aug = games
            .SelectMany(g => (g.Stats?.Augments ?? []).Distinct().Select(a => (Name: a, Game: g)))
            .GroupBy(x => x.Name);
        if (aug.Any())
            Add(
                Card(
                    Text(L.T("Augment results"), 18),
                    Text(
                        string.Join(
                            "\n",
                            aug.OrderByDescending(g => g.Count())
                                .Select(g =>
                                {
                                    var recorded = g.Select(x => x.Game.Stats!)
                                        .Where(s => s.Seconds > 0)
                                        .ToArray();
                                    return L.Aug(g.Key)
                                        + "    "
                                        + Session.Score(g.Select(x => x.Game))
                                        + (
                                            recorded.Length > 0
                                                ? $"    KDA {(double)recorded.Sum(s => s.Kills + s.Assists) / Math.Max(1, recorded.Sum(s => s.Deaths)):0.00}"
                                                : ""
                                        );
                                })
                        )
                    )
                )
            );
        var ordered = games.OrderBy(x => x.Time).ToList();
        var afterLoss = ordered.Where(
            (x, i) => i >= 2 && ordered[i - 1].Result == "Loss" && ordered[i - 2].Result == "Loss"
        );
        Add(Text(L.T("After two losses   ") + Session.Score(afterLoss)));
        void Annotate(Entry entry)
        {
            var stats = entry.Stats ?? new GameDetails();
            var notes = Input(L.T("Notes"), stats.Notes, 340);
            var duo = Input(L.T("Duo partner"), stats.Duo);
            var augments = (stats.Augments ?? []).ToList();
            var chosen = Text(Ordered(augments.Select(L.Aug).ToArray()));
            var picker = Choice(data.Effects.Keys.Order(), data.Effects.Keys.First(), 245, L.Aug);
            var lp = Input(L.T("LP"), entry.Lp?.ToString(), 105);
            var view = new Window
            {
                Title = L.Hero(entry.Champion) + "  /  " + L.T("Match notes"),
                Width = 700,
                Height = 480,
            };
            view.Content = new ScrollViewer
            {
                Content = Card(
                    Text(L.Hero(entry.Champion) + "   " + L.T(entry.Result), 21),
                    Text(stats.Line),
                    Text(Ordered((stats.Items ?? []).Select(L.Item).ToArray())),
                    Text(stats.Runes + "    " + stats.Spells),
                    Row(notes, duo, lp),
                    chosen,
                    Row(picker, Btn(L.T("Add"), () =>
                        {
                            if (!augments.Contains(Chosen(picker)))
                                augments.Add(Chosen(picker));
                            chosen.Text = Ordered(augments.Select(L.Aug).ToArray());
                        }), Btn(L.T("Undo"), () =>
                        {
                            if (augments.Count > 0)
                                augments.RemoveAt(augments.Count - 1);
                            chosen.Text = Ordered(augments.Select(L.Aug).ToArray());
                        })),
                    Btn(L.T("Save match"), () =>
                    {
                        if (Val(lp) != "" && !int.TryParse(Val(lp), out _))
                        {
                            notice.Text = L.T("Enter signed LP");
                            return;
                        }
                        session.Edit(
                            entry with
                            {
                                Lp = int.TryParse(Val(lp), out var n) ? n : null,
                                Stats = stats with
                                {
                                    Duo = Val(duo),
                                    Notes = Val(notes),
                                    Augments = augments.ToArray(),
                                },
                            }
                        );
                        view.Close();
                        Navigate(section);
                    })
                ),
            };
            view.Show(this);
        }
        Add(Text(L.T("Match details   /   recent 50"), 18));
        foreach (var game in games.Take(50))
            Add(
                Row(
                    Btn($"{game.Time:g}   {L.Hero(game.Champion)}   {L.T(game.Result)}", () =>
                        Annotate(game)
                    ),
                    Text(game.Stats?.Line ?? L.T("Details unavailable"), 13)
                )
            );
    }
}
