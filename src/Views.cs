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

    async void Portrait(Image img, string champ)
    {
        var slug = Catalog.Heroes.Values.FirstOrDefault(x => x[0] == champ)?[1];
        if (slug == null)
            return;
        try
        {
            var file = store.PathFor(slug + ".png");
            if (!File.Exists(file))
            {
                var bytes = await images.GetByteArrayAsync(
                    $"https://ddragon.leagueoflegends.com/cdn/16.24.1/img/champion/{slug}.png"
                );
                await File.WriteAllBytesAsync(file, bytes);
            }
            if (img.Tag?.ToString() == champ)
                img.Source = new Bitmap(file);
        }
        catch
        { /* Offline portraits are optional. */
        }
    }

    static ComboBox Picker(string? selected = null) =>
        new()
        {
            ItemsSource = Catalog.Heroes.Values.Select(x => x[0]).Order().ToArray(),
            SelectedItem = selected,
            PlaceholderText = "Select champion",
            Width = 190,
        };

    void Pool()
    {
        var p = Editing;
        var query = Input("Search champions", "", 210);
        var choices = Picker();
        var icon = new Image { Width = 54, Height = 54 };
        var guidance = Text("", 13);
        TextBox rune = Input("Rune page"),
            spells = Input("Summoner spells"),
            skin = Input("Preferred skin"),
            tier = Input("Tier", "A", 95),
            build = Input("Build notes", "", 320),
            combo = Input("Favourite augment combinations", "", 320);
        void Select(string name)
        {
            icon.Tag = name;
            icon.Source = null;
            Portrait(icon, name);
            var c = p.Pool.Find(x => x.Champion == name) ?? new Loadout(name);
            rune.Text = c.Runes;
            spells.Text = c.Spells;
            skin.Text = c.Skin;
            tier.Text = c.Tier;
            build.Text = c.Build;
            combo.Text = c.Combos;
            guidance.Text = Catalog.Guide(Catalog.Tags(name).FirstOrDefault() ?? "");
        }
        choices.SelectionChanged += (_, _) =>
        {
            if (choices.SelectedItem is string n)
                Select(n);
        };
        query.TextChanged += (_, _) =>
        {
            var names = Catalog
                .Heroes.Values.Select(x => x[0])
                .Where(x => x.Contains(Val(query), StringComparison.OrdinalIgnoreCase))
                .Order()
                .ToArray();
            choices.ItemsSource = names;
            choices.SelectedIndex = names.Length == 0 ? -1 : 0;
        };
        Add(
            Text("Editing   /   " + p.Name, 18),
            Card(
                Row(icon, query, choices),
                guidance,
                Row(rune, spells, skin, tier),
                Row(build, combo),
                Btn("Save champion", () =>
                {
                    if (choices.SelectedItem is not string n)
                        return;
                    var c = new Loadout(
                        n,
                        Val(rune),
                        Val(spells),
                        Val(skin),
                        Val(build),
                        Val(tier),
                        Val(combo)
                    );
                    int i = p.Pool.FindIndex(x => x.Champion == n);
                    if (i < 0)
                        p.Pool.Add(c);
                    else
                        p.Pool[i] = c;
                    Save();
                    Navigate(section);
                })
            ),
            Text("Priority   /   Drag the handle or use the arrows", 14)
        );
        void Move(int from, int to)
        {
            if (from < 0 || from >= p.Pool.Count || to < 0 || to >= p.Pool.Count || from == to)
                return;
            var x = p.Pool[from];
            p.Pool.RemoveAt(from);
            p.Pool.Insert(to, x);
            Save();
            Navigate(section);
        }
        int dragging = -1;
        foreach (var c in p.Pool)
        {
            var i = p.Pool.IndexOf(c);
            var handle = Text("☰   " + (i + 1), 18);
            var item = Card(Row(handle, Btn(c.Champion, () =>
                    {
                        choices.ItemsSource = Catalog
                            .Heroes.Values.Select(x => x[0])
                            .Append(c.Champion)
                            .Distinct()
                            .Order()
                            .ToArray();
                        choices.SelectedItem = c.Champion;
                        Select(c.Champion);
                    }), Text("Tier " + c.Tier), Btn("↑", () => Move(i, i - 1)), Btn("↓", () => Move(i, i + 1)), Btn("Remove", () =>
                    {
                        p.Pool.Remove(c);
                        Save();
                        Navigate(section);
                    })), Text(string.Join("   ·   ", new[] { c.Runes, c.Spells, c.Skin, c.Build, c.Combos }.Where(x => x != "")), 13));
            handle.PointerPressed += (_, e) =>
            {
                dragging = i;
                e.Pointer.Capture(handle);
            };
            handle.PointerReleased += (_, e) =>
            {
                var point = e.GetPosition(page);
                e.Pointer.Capture(null);
                var target = page
                    .Children.Skip(3)
                    .ToList()
                    .FindIndex(x => x.Bounds.Contains(point));
                Move(dragging, target);
                dragging = -1;
            };
            Add(item);
        }
    }

    void Mayhem()
    {
        var pick = Picker(session.Current.Champion);
        var filter = Input("Search effects or items", "", 265);
        var tip = Text("");
        var list = Col();
        void Search()
        {
            list.Children.Clear();
            string name = pick.SelectedItem?.ToString() ?? "",
                tag = Catalog.Tags(name).FirstOrDefault() ?? "";
            var keys = Catalog.Keywords(tag);
            var personal = Editing.Pool.Find(x => x.Champion == name);
            tip.Text =
                Catalog.Guide(tag)
                + (personal == null ? "" : "\n" + personal.Build + "   /   " + personal.Combos);
            var results = Catalog
                .Augments.Where(x =>
                    (x.Key + " " + x.Value).Contains(
                        Val(filter),
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                .Select(x =>
                    (
                        x.Key,
                        x.Value,
                        Hits: keys.Where(k =>
                                x.Value.Contains(k, StringComparison.OrdinalIgnoreCase)
                            )
                            .ToArray()
                    )
                )
                .OrderByDescending(x => x.Hits.Length)
                .ThenBy(x => x.Key);
            foreach (var x in results)
                list.Children.Add(
                    Card(Text(x.Key, 18), Text(x.Value), Text(string.Join("  ·  ", x.Hits), 12))
                );
        }
        pick.SelectionChanged += (_, _) => Search();
        filter.TextChanged += (_, _) => Search();
        Add(
            Card(Text("Bench", 17), bench, team),
            Row(pick, filter),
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
        var rows = session.Rows;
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
                    $"{today.Count(x => x.Result == "Dodge")} dodges    ·    {games.Sum(x => x.Lp ?? 0):+0;-0;0} recorded LP    ·    {today.Select(x => x.Queue).DefaultIfEmpty().Average():0}s average queue    ·    {today.Sum(x => x.Draft) / 60.0:0.0} min drafting"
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
                ("Champion", x => x.Champion == "" ? "Unknown" : x.Champion),
                ("Finish time", x => $"{x.Time.Hour / 6 * 6:00}–{x.Time.Hour / 6 * 6 + 6:00}"),
                ("Time since launch", x =>
                    x.Minute < 60 ? "Under 1h"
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
            Text("Recall 0.1.0  ·  Close to tray. Use Quit in the tray to exit.")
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
