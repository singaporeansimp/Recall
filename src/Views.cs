using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Microsoft.Win32;
using Velopack;

namespace Recall;

public partial class Shell
{
    static readonly HttpClient images = new() { Timeout = TimeSpan.FromSeconds(6) };

    static ComboBox Picker(string? selected = null) =>
        new()
        {
            ItemsSource = Catalog.Heroes.Values.Select(x => x[0]).Order().ToArray(),
            SelectedItem = selected,
            ItemTemplate = L.Template(L.Hero),
            PlaceholderText = L.T("Select champion"),
            Width = 190,
        };

    void Mayhem()
    {
        var pick = Picker(session.Current.Champion);
        var filter = Input(L.T("Search effects or items"), "", 265);
        var rarity = Choice(["All", "Silver", "Gold", "Prismatic"], "All");
        var tip = Text("");
        var list = Col();
        void Search()
        {
            list.Children.Clear();
            string name = pick.SelectedItem?.ToString() ?? "",
                tag = Catalog.Tags(name).FirstOrDefault() ?? "";
            var keys = Catalog.Keywords(tag);
            var personal = Editing.For(editRole).Find(x => x.Champion == name);
            tip.Text =
                L.T(Catalog.Guide(tag))
                + (personal == null ? "" : "\n" + personal.Build + "   /   " + personal.Combos);
            var results = Reference
                .Current.Effects.Where(x =>
                    (Chosen(rarity) == "All" || Chosen(rarity) == x.Value.Grade)
                    && (
                        x.Key
                        + " "
                        + x.Value.Text
                        + " "
                        + L.Aug(x.Key)
                        + " "
                        + L.Game("effect", x.Value.Id, "")
                    ).Contains(Val(filter), StringComparison.OrdinalIgnoreCase)
                )
                .Select(x =>
                    (
                        x.Key,
                        x.Value,
                        Hits: keys.Where(k =>
                                x.Value.Text.Contains(k, StringComparison.OrdinalIgnoreCase)
                            )
                            .ToArray()
                    )
                )
                .OrderByDescending(x => x.Hits.Length)
                .ThenBy(x => x.Key);
            foreach (var x in results)
            {
                var related = Editing
                    .For(editRole)
                    .Where(c => c.Augments?.Contains(x.Key) == true)
                    .Select(c => L.Hero(c.Champion) + " · " + c.Variant);
                list.Children.Add(
                    Card(
                        Row(
                            Art("https://raw.communitydragon.org/latest/game/" + x.Value.Icon, 40),
                            Text(L.Aug(x.Key), 18),
                            Text(L.T(x.Value.Grade))
                        ),
                        Text(L.Game("effect", x.Value.Id, x.Value.Text)),
                        Text(string.Join(" · ", x.Hits.Select(L.T).Concat(related)), 12)
                    )
                );
            }
        }
        rarity.SelectionChanged += (_, _) => Search();
        pick.SelectionChanged += (_, _) => Search();
        filter.TextChanged += (_, _) => Search();
        Add(
            Card(Text(L.T("Bench"), 17), bench, team),
            Row(pick, filter, rarity),
            tip,
            Text(
                L.T(
                    "English reference · sorted by class keyword overlap. Values marked … depend on the game. Verify effects in the client."
                ),
                13
            ),
            list
        );
        Search();
    }

    void Stats()
    {
        accountView ??= session.Current.Account;
        var choices = session
            .Rows.Select(x => x.Account)
            .Append(session.Current.Account)
            .Distinct()
            .ToArray();
        if (!prefs.Streamer)
            Add(
                Row(
                    choices
                        .Select(x =>
                            Btn(
                                (accountView == x ? "✓ " : "")
                                    + (x == "" ? L.T("Local / legacy") : x),
                                () =>
                                {
                                    accountView = x;
                                    Navigate(section);
                                }
                            )
                        )
                        .ToArray()
                )
            );
        else
            accountView = session.Current.Account;
        var rows = session.Rows.Where(x => x.Account == accountView).ToList();
        var today = rows.Where(x => x.Time.Date == DateTime.Today).ToList();
        var champ = Picker(session.Current.Champion);
        var lp = Input(L.T("LP change"), "", 120);
        void Manual(string result)
        {
            if (champ.SelectedItem is not string c)
            {
                notice.Text = L.T("Choose a champion");
                return;
            }
            if (accountView != session.Current.Account)
            {
                notice.Text = L.T("Choose the active account");
                return;
            }
            if (!session.Record(result, c, int.TryParse(Val(lp), out var n) ? n : null))
                notice.Text = L.T("Game already recorded");
            Navigate(section);
        }
        var games = today.Where(x => x.Result != "Dodge").ToList();
        Add(
            Card(
                Text(L.T("Today   /   ") + games.Count + " " + L.T("games"), 16),
                Text(Session.Score(today), 23),
                Text(
                    $"{today.Count(x => x.Result == "Dodge")} {L.T("dodges")}    ·    {games.Sum(x => x.Lp ?? 0):+0;-0;0} {L.T("recorded LP")}    ·    {today.Where(x => x.Queue > 0).Select(x => x.Queue).DefaultIfEmpty().Average():0}s {L.T("average queue")}    ·    {today.Sum(x => x.Draft) / 60.0:0.0} {L.T("min drafting")}"
                )
            ),
            Text(L.T("Add missing result"), 17),
            Row(
                champ,
                lp,
                Btn(L.T("Win"), () => Manual("Win")),
                Btn(L.T("Loss"), () => Manual("Loss")),
                Btn(L.T("Refresh"), () => Navigate(section))
            )
        );
        foreach (
            var (label, group) in new (string, Func<Entry, string>)[]
            {
                ("Role", x => x.Role == "" ? "Unknown" : x.Role),
                ("Duo partner", x =>
                    prefs.Streamer ? "Hidden"
                    : string.IsNullOrEmpty(x.Stats?.Duo) ? "Unspecified"
                    : x.Stats.Duo
                ),
                ("Pool choice", x =>
                    x.Priority is not { Length: > 0 } ? "Unknown"
                    : x.Champion == x.Priority[0] ? "First"
                    : x.Priority.Contains(x.Champion) ? "Backup"
                    : "Outside pool"
                ),
                ("Champion", x => x.Champion == "" ? "Unknown" : x.Champion),
                ("Finish time", x => $"{x.Time.Hour / 6 * 6:00}–{x.Time.Hour / 6 * 6 + 6:00}"),
                ("Time since launch", x =>
                    x.Minute < 0 ? "Imported"
                    : x.Minute < 60 ? "Under 1h"
                    : x.Minute < 120 ? "1–2h"
                    : "2h+"
                ),
            }
        )
        {
            var lines = rows.Where(x => x.Result != "Dodge")
                .GroupBy(group)
                .OrderByDescending(g => g.Count())
                .Select(g =>
                    (
                        label == "Duo partner" && g.Key != "Hidden" && g.Key != "Unspecified"
                            ? g.Key
                            : L.T(L.Hero(g.Key))
                    )
                    + "     "
                    + ScoreLine(g)
                );
            Add(
                Card(
                    Text(L.T(label) + "  /  " + L.T("all sessions"), 17),
                    Text(lines.Any() ? string.Join("\n", lines) : L.T("No games yet"))
                )
            );
        }
        Insights(rows.Where(x => x.Result != "Dodge").ToList());
        Add(Text(L.T("History"), 19));
        foreach (var x in rows.Take(100))
            Add(
                Text(
                    $"{x.Time:g}    {L.T(x.Mode)}    {L.Hero(x.Champion)}    {L.T(x.Result)}    {x.Queue}s {L.T("queue")}    {x.Draft}s {L.T("draft")}   {x.Lp?.ToString() ?? "—"} {L.T("LP")}",
                    14
                )
            );
        static string ScoreLine(IEnumerable<Entry> g) => Session.Score(g);
    }

    void Settings()
    {
        if (section == "Notifications")
        {
            AudioSettings();
            var sound = Input(L.T("Absolute path to a local WAV file"), prefs.Sound, 390);
            Add(
                Card(
                    Check(L.T("Desktop popups"), prefs.Desktop, b => prefs.Desktop = b),
                    Check(L.T("Play a sound"), prefs.Audio, b => prefs.Audio = b),
                    Row(sound, Btn(L.T("Save sound"), () =>
                        {
                            prefs.Sound = Val(sound);
                            Save();
                        }))
                ),
                Fold(
                    "Telegram & Discord",
                    Text(
                        L.T(
                            "Set RECALL_DISCORD_WEBHOOK or both RECALL_TELEGRAM_TOKEN and RECALL_TELEGRAM_CHAT in your environment, then restart. Messages contain match events and champion names."
                        )
                    ),
                    Check(L.T("Send events to configured channels"), prefs.Remote, b =>
                        prefs.Remote = b
                    ),
                    Btn(L.T("Send test to enabled channels"), () =>
                        Notify("Recall test notification")
                    )
                )
            );
            return;
        }
        DesktopSettings();
        var color = Input(L.T("Hex colour"), prefs.Accent);
        Add(
            Fold(
                "Stream",
                Check(L.T("Hide Riot ID and rank in overview and overlay"), prefs.Streamer, b =>
                    prefs.Streamer = b
                ),
                Check(L.T("Enable OBS browser source"), prefs.Overlay, b => prefs.Overlay = b),
                Text(L.T("Use this local file in OBS"), 13),
                Text(store.PathFor("overlay.html")),
                Row(color, Btn(L.T("Apply accent"), () =>
                    {
                        if (
                            System.Text.RegularExpressions.Regex.IsMatch(
                                Val(color),
                                "^#[0-9a-fA-F]{6}$"
                            )
                        )
                        {
                            prefs.Accent = Val(color);
                            Save();
                        }
                    }))
            ),
            Check(L.T("Light theme"), prefs.Light, b =>
            {
                prefs.Light = b;
                ApplyTheme();
                Navigate(section);
            })
        );
        if (OperatingSystem.IsWindows())
        {
            const string key = @"Software\Microsoft\Windows\CurrentVersion\Run";
            using var run = Registry.CurrentUser.OpenSubKey(key);
            Add(Check(L.T("Start Recall at sign-in"), run?.GetValue("Recall") != null, b =>
                {
                    if (!OperatingSystem.IsWindows())
                        return;
                    using var write = Registry.CurrentUser.CreateSubKey(key);
                    if (b)
                        write.SetValue("Recall", "\"" + Environment.ProcessPath + "\"");
                    else
                        write.DeleteValue("Recall", false);
                }));
        }
        Add(
            Row(
                Btn(L.T("Open data folder"), () =>
                    Process.Start(
                        new ProcessStartInfo(store.PathFor("")) { UseShellExecute = true }
                    )
                ),
                Btn(L.T("Check for updates"), CheckUpdates)
            ),
            Text(
                $"Recall {typeof(App).Assembly.GetName().Version?.ToString(3)}  ·  {L.T("Use Quit in the tray to exit.")}"
            )
        );
    }

    async void CheckUpdates()
    {
        try
        {
            var manager = new UpdateManager(
                new Velopack.Sources.GithubSource(
                    "https://github.com/singaporeansimp/Recall",
                    null,
                    false
                )
            );
            if (!manager.IsInstalled)
            {
                notice.Text = L.T("Portable build · updates require installation");
                return;
            }
            var update = await manager.CheckForUpdatesAsync();
            if (update == null)
            {
                notice.Text = L.T("Up to date");
                return;
            }
            Add(
                Btn(
                    L.T("Install ") + update.TargetFullRelease.Version + " " + L.T("and restart"),
                    async () =>
                    {
                        try
                        {
                            await manager.DownloadUpdatesAsync(update);
                            manager.ApplyUpdatesAndRestart(update);
                        }
                        catch (Exception ex)
                        {
                            Report(ex);
                        }
                    }
                )
            );
        }
        catch (Exception e)
        {
            Report(e);
        }
    }
}
