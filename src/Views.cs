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
            PlaceholderText = "Select champion",
            Width = 190,
        };

    void Mayhem()
    {
        var pick = Picker(session.Current.Champion);
        var filter = Input("Search effects or items", "", 265);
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
                Catalog.Guide(tag)
                + (personal == null ? "" : "\n" + personal.Build + "   /   " + personal.Combos);
            var results = Reference
                .Current.Effects.Where(x =>
                    (Chosen(rarity) == "All" || Chosen(rarity) == x.Value.Grade)
                    && (x.Key + " " + x.Value.Text).Contains(
                        Val(filter),
                        StringComparison.OrdinalIgnoreCase
                    )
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
                    .Select(c => c.Champion + " · " + c.Variant);
                list.Children.Add(
                    Card(
                        Row(
                            Art("https://raw.communitydragon.org/latest/game/" + x.Value.Icon, 40),
                            Text(x.Key, 18),
                            Text(x.Value.Grade)
                        ),
                        Text(x.Value.Text),
                        Text(string.Join(" · ", x.Hits.Concat(related)), 12)
                    )
                );
            }
        }
        rarity.SelectionChanged += (_, _) => Search();
        pick.SelectionChanged += (_, _) => Search();
        filter.TextChanged += (_, _) => Search();
        Add(
            Card(Text("Bench", 17), bench, team),
            Row(pick, filter, rarity),
            tip,
            Text(
                "English reference · sorted by class keyword overlap. Values marked … depend on the game. Verify effects in the client.",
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
                                (accountView == x ? "✓ " : "") + (x == "" ? "Local / legacy" : x),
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
        var lp = Input("LP change", "", 120);
        void Manual(string result)
        {
            if (champ.SelectedItem is not string c)
            {
                notice.Text = "Choose a champion";
                return;
            }
            if (accountView != session.Current.Account)
            {
                notice.Text = "Choose the active account";
                return;
            }
            if (!session.Record(result, c, int.TryParse(Val(lp), out var n) ? n : null))
                notice.Text = "Game already recorded";
            Navigate(section);
        }
        var games = today.Where(x => x.Result != "Dodge").ToList();
        Add(
            Card(
                Text("Today   /   " + games.Count + " games", 16),
                Text(Session.Score(today), 23),
                Text(
                    $"{today.Count(x => x.Result == "Dodge")} dodges    ·    {games.Sum(x => x.Lp ?? 0):+0;-0;0} recorded LP    ·    {today.Where(x => x.Queue > 0).Select(x => x.Queue).DefaultIfEmpty().Average():0}s average queue    ·    {today.Sum(x => x.Draft) / 60.0:0.0} min drafting"
                )
            ),
            Text("Add missing result", 17),
            Row(
                champ,
                lp,
                Btn("Win", () => Manual("Win")),
                Btn("Loss", () => Manual("Loss")),
                Btn("Refresh", () => Navigate(section))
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
                .Select(g => g.Key + "     " + ScoreLine(g));
            Add(
                Card(
                    Text(label + "  /  all sessions", 17),
                    Text(lines.Any() ? string.Join("\n", lines) : "No games yet")
                )
            );
        }
        Insights(rows.Where(x => x.Result != "Dodge").ToList());
        Add(Text("History", 19));
        foreach (var x in rows.Take(100))
            Add(
                Text(
                    $"{x.Time:g}    {x.Mode}    {x.Champion}    {x.Result}    {x.Queue}s queue    {x.Draft}s draft   {x.Lp?.ToString() ?? "—"} LP",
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
            var sound = Input("Absolute path to a local WAV file", prefs.Sound, 390);
            Add(
                Card(
                    Check("Desktop popups", prefs.Desktop, b => prefs.Desktop = b),
                    Check("Play a sound", prefs.Audio, b => prefs.Audio = b),
                    Row(sound, Btn("Save sound", () =>
                        {
                            prefs.Sound = Val(sound);
                            Save();
                        }))
                ),
                Card(
                    Text("Telegram & Discord", 19),
                    Text(
                        "Set RECALL_DISCORD_WEBHOOK or both RECALL_TELEGRAM_TOKEN and RECALL_TELEGRAM_CHAT in your environment, then restart. Messages contain match events and champion names."
                    ),
                    Check("Send events to configured channels", prefs.Remote, b =>
                        prefs.Remote = b
                    ),
                    Btn("Send test to enabled channels", () => Notify("Recall test notification"))
                )
            );
            return;
        }
        DesktopSettings();
        var color = Input("Hex colour", prefs.Accent);
        Add(
            Card(
                Check("Hide Riot ID and rank in overview and overlay", prefs.Streamer, b =>
                    prefs.Streamer = b
                ),
                Check("Enable OBS browser source", prefs.Overlay, b => prefs.Overlay = b),
                Text("Use this local file in OBS", 13),
                Text(store.PathFor("overlay.html")),
                Row(color, Btn("Apply accent", () =>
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
            Check("Light theme", prefs.Light, b =>
            {
                prefs.Light = b;
                ApplyTheme();
            })
        );
        if (OperatingSystem.IsWindows())
        {
            const string key = @"Software\Microsoft\Windows\CurrentVersion\Run";
            using var run = Registry.CurrentUser.OpenSubKey(key);
            Add(Check("Start Recall at sign-in", run?.GetValue("Recall") != null, b =>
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
                Btn("Open data folder", () =>
                    Process.Start(
                        new ProcessStartInfo(store.PathFor("")) { UseShellExecute = true }
                    )
                ),
                Btn("Check for updates", CheckUpdates)
            ),
            Text(
                $"Recall {typeof(App).Assembly.GetName().Version?.ToString(3)}  ·  Use Quit in the tray to exit."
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
                notice.Text = "Portable build · updates require installation";
                return;
            }
            var update = await manager.CheckForUpdatesAsync();
            if (update == null)
            {
                notice.Text = "Up to date";
                return;
            }
            Add(Btn("Install " + update.TargetFullRelease.Version + " and restart", async () =>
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
                }));
        }
        catch (Exception e)
        {
            Report(e);
        }
    }
}
