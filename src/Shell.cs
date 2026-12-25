using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;

namespace Recall;

public partial class Shell : Window
{
    readonly Store store;
    readonly Journal journal;
    readonly Session session;
    readonly Preferences prefs;
    public readonly ReadyGate Gate = new();
    readonly StackPanel page = new() { Spacing = 15, Margin = new(32, 25) };
    readonly StackPanel nav = new() { Spacing = 2, Margin = new(16, 19) };
    readonly TextBlock status = Text("", 14),
        notice = Text("", 13),
        phase = Text("", 32),
        details = Text(""),
        team = Text(""),
        summary = Text("", 19),
        bench = Text(""),
        active = Text("");
    readonly ToggleSwitch auto = new();
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    string section = "Overview";
    string lastBench = "";
    Profile Editing => prefs.Profiles.Single(x => x.Name == prefs.Active);
    static readonly IBrush mint = Brush.Parse("#68E6C6");

    static TextBlock Text(string t, int size = 15) =>
        new()
        {
            Text = t,
            FontSize = size,
            TextWrapping = TextWrapping.Wrap,
            FontWeight = size >= 18 ? FontWeight.SemiBold : FontWeight.Normal,
        };

    static StackPanel Col(params Control[] controls)
    {
        var x = new StackPanel { Spacing = 9 };
        foreach (var c in controls)
            x.Children.Add(c);
        return x;
    }

    static WrapPanel Row(params Control[] controls)
    {
        var x = new WrapPanel();
        foreach (var c in controls)
        {
            c.Margin = new(0, 0, 10, 7);
            x.Children.Add(c);
        }
        return x;
    }

    static Border Card(params Control[] controls) =>
        new()
        {
            Child = Col(controls),
            Background = Brush.Parse("#207899A7"),
            Padding = new(20),
            CornerRadius = new(4),
            BorderBrush = Brush.Parse("#667D7556"),
            BorderThickness = new(1),
        };

    static TextBox Input(string hint, string? val = "", int width = 185) =>
        new()
        {
            Watermark = hint,
            Text = val,
            Width = width,
        };

    static string Val(TextBox t) => t.Text?.Trim() ?? "";

    Button Btn(string label, Action run)
    {
        var b = new Button
        {
            Content = label,
            Padding = new(14, 9),
            CornerRadius = new(3),
            BorderBrush = Brush.Parse("#A48C5D"),
            Background = Brush.Parse("#237AA3A9"),
        };
        b.Click += (_, _) =>
        {
            try
            {
                run();
            }
            catch (Exception ex)
            {
                Report(ex);
            }
        };
        return b;
    }

    void Add(params Control[] controls)
    {
        foreach (var c in controls)
            page.Children.Add(c);
    }

    public Shell(Store data)
    {
        store = data;
        FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI, DejaVu Sans, Noto Sans CJK SC");
        prefs = store.Open();
        L.Use(prefs.Language);
        Reference.Load(store);
        Gate.Policy = prefs.Rules;
        journal = new(store.PathFor("history.sqlite"));
        session = new(journal, prefs);

        Width = 1080;
        Height = 765;
        MinWidth = 860;
        MinHeight = 590;
        ApplyTheme();
        auto.IsChecked = Gate.Enabled = prefs.AutoAccept;
        auto.IsCheckedChanged += (_, _) =>
        {
            Gate.Enabled = auto.IsChecked == true;
            prefs.AutoAccept = Gate.Enabled && !prefs.Rules.Once && prefs.Rules.Minutes == 0;
            Save();
        };
        Rail();
        var rail = new Border
        {
            Child = new ThemeVariantScope
            {
                Child = new ScrollViewer { Content = nav },
                RequestedThemeVariant = ThemeVariant.Dark,
            },
            Background = Brush.Parse("#06111C"),
            Width = 236,
            BorderThickness = new(0, 0, 1, 0),
            BorderBrush = Brush.Parse("#66563F"),
        };
        var root = new DockPanel();
        DockPanel.SetDock(rail, Dock.Left);
        root.Children.Add(rail);
        scroll.Content = page;
        root.Children.Add(scroll);
        Content = desktopRoot = new LayoutTransformControl { Child = root };
        File.Copy(
            Path.Combine(AppContext.BaseDirectory, "overlay.html"),
            store.PathFor("overlay.html"),
            true
        );
        Alerts.WriteOverlay(store, prefs, session);
        notice.Text = L.T(store.Warning);
        Navigate("Overview");
        Draw();
        clock.Tick += (_, _) =>
        {
            Draw();
            TickDesktop();
            if (prefs.Overlay && session.Queued != null)
                try
                {
                    Alerts.WriteOverlay(store, prefs, session);
                }
                catch (Exception e)
                {
                    Report(e);
                }
        };
        InitDesktop();
        clock.Start();
    }

    void ApplyTheme()
    {
        RequestedThemeVariant = prefs.Light ? ThemeVariant.Light : ThemeVariant.Dark;
        Background = Brush.Parse(prefs.Light ? "#F4F7FB" : "#091929");
    }

    public void Toggle() => auto.IsChecked = !Gate.Enabled;

    public void Cleanup()
    {
        EndDesktop();
        clock.Stop();
        journal.Dispose();
        prefs.Overlay = false;
        Alerts.WriteOverlay(store, prefs, session);
    }

    public void Report(Exception e)
    {
        notice.Text = L.T("Action failed · ") + e.GetType().Name;
        LogHealth(session.Current, e.GetType().Name);
    }

    void Save()
    {
        try
        {
            Gate.Policy = prefs.Rules;
            prefs.AutoAccept = Gate.Enabled && !prefs.Rules.Once && prefs.Rules.Minutes == 0;
            store.Save(prefs);
            notice.Text = L.T("Settings saved");
            Alerts.WriteOverlay(store, prefs, session);
            Draw();
        }
        catch (Exception e)
        {
            Report(e);
        }
    }

    void Draw()
    {
        var f = session.Current;
        var p = prefs.Select(f).Live(f.Role);
        status.Text =
            L.Event(f.Phase) + "   /   " + L.T(Gate.Enabled ? Gate.State : Gate.Paused ?? "Off");
        phase.Text =
            L.Event(f.Phase)
            + (
                session.Queued != null
                    ? $"    {session.Elapsed / 60:00}:{session.Elapsed % 60:00}"
                    : ""
            );
        details.Text = string.Join(
            "   ·   ",
            new[]
            {
                L.T(f.Queue == "" ? f.Mode : Modes.Names.GetValueOrDefault(f.Queue, f.Mode)),
                L.Role(f.Role),
                L.Hero(f.Champion),
                prefs.Streamer ? "" : f.Account,
                prefs.Streamer ? "" : L.Rank(f.Rank),
            }.Where(x => x != "")
        );
        active.Text =
            (prefs.Streamer ? L.T("Profile hidden") : p.Name)
            + "\n"
            + (
                p.Pool.Count == 0
                    ? L.T("Add champions in Champion pool")
                    : string.Join(
                        "   →   ",
                        p.Pool.Select(c => L.Hero(c.Champion)).Distinct().Take(5)
                    )
            )
            + (p.Bans != "" ? "\n" + L.T("Bans") + "   " + L.Team(p.Bans) : "");
        if (p.Pool.Find(c => c.Champion == f.Champion) is { } pick)
            active.Text +=
                "\n"
                + string.Join(
                    "  ·  ",
                    new[]
                    {
                        pick.Variant,
                        pick.Runes,
                        pick.D + pick.F == 0
                            ? pick.Spells
                            : L.Spell(pick.D) + " / " + L.Spell(pick.F),
                        L.Game("skin", pick.SkinId, pick.Skin),
                        pick.Build,
                    }.Where(x => x != "")
                );
        if (section == "Overview")
        {
            lineup.IsVisible = f.Team != "" || f.Bench != "";
            var heroes = p.Pool.Select(c => c.Champion).Distinct().Take(5).ToArray();
            var key = string.Join(",", heroes);
            if (key != portraitKey)
            {
                portraitKey = key;
                portraits.Children.Clear();
                foreach (var hero in heroes)
                {
                    var image = Art(Face(hero), 44);
                    image.Margin = new(0, 0, 6, 0);
                    ToolTip.SetTip(image, L.Hero(hero));
                    portraits.Children.Add(image);
                }
            }
        }
        team.Text =
            f.Team == ""
                ? L.T("Waiting for picks")
                : L.Team(f.Team) + "\n" + Catalog.Composition(f.Team);
        bench.Text =
            f.Bench == ""
                ? L.T("No bench available")
                : string.Join(
                    "    ",
                    f.Bench.Split(", ")
                        .Select(n =>
                            p.Pool.Any(c => c.Champion == n) ? "★ " + L.Hero(n) : L.Hero(n)
                        )
                );
        summary.Text =
            Session.Score(session.Recent)
            + "     /     "
            + session.Recent.Count(x => x.Result == "Dodge")
            + " "
            + L.T("dodges");
    }

    string lastNotice = "";

    public void Refresh(Frame f, string note)
    {
        var p = prefs.Select(f).Live(f.Role);
        if (session.Current.Phase != f.Phase)
            lastNotice = "";
        var prev = session.Current;
        var events = session.Apply(f).ToList();
        OnUpdate(prev, f, events);
        if (note != "")
        {
            notice.Text = L.Event(note);
            if (note != lastNotice && f.Phase == "ReadyCheck")
                events.Add(note);
            lastNotice = note;
        }
        if (note == "Match accepted")
            events.RemoveAll(x => x.StartsWith("Match found"));
        foreach (var name in f.Bench.Split(", ").Except(lastBench.Split(", ")))
            if (p.Pool.Any(x => x.Champion == name))
                events.Add(name + " is on the bench");
        lastBench = f.Bench;
        if (p.Alerts)
            foreach (var e in events.Distinct())
                Notify(e);
        Draw();
        if (prefs.Overlay)
            Alerts.WriteOverlay(store, prefs, session);
    }

    async void Notify(string message)
    {
        try
        {
            SendLocal(message);
            if (prefs.Remote)
                await Alerts.Send(L.Event(message));
        }
        catch (Exception e)
        {
            Report(e);
        }
    }

    public void Navigate(string name)
    {
        section = name;
        foreach (var b in nav.Children.OfType<Button>())
        {
            bool selected = b.Tag?.ToString() == name;
            b.Background = Brush.Parse(selected ? "#18404A" : "#00000000");
            b.BorderBrush = selected ? gold : Brushes.Transparent;
            b.Foreground = selected ? Brushes.White : Brush.Parse("#C3CCDA");
        }
        scroll.Offset = default;
        // Detach reusable live labels before changing views.
        foreach (var t in new[] { phase, details, summary, active, team, bench })
            if (t.Parent is Panel parent)
                parent.Children.Remove(t);
        page.Children.Clear();
        var title = Text(L.T(name), 28);
        title.FontFamily = new FontFamily(
            "Georgia, Microsoft YaHei UI, DejaVu Serif, Noto Sans CJK SC"
        );
        if (!prefs.Light)
            title.Foreground = gold;
        Add(title);
        switch (name)
        {
            case "Overview":
                Dashboard();
                break;
            case "Ready checks":
                ReadySettings();
                break;
            case "Live draft":
                DraftView();
                break;
            case "Diagnostics":
                Diagnostics();
                break;
            case "Tier list":
                TierList();
                break;
            case "Profiles":
                Profiles();
                break;
            case "Champion pool":
                Pool();
                break;
            case "Mayhem":
                Mayhem();
                break;
            case "Statistics":
                Stats();
                break;
            default:
                Settings();
                break;
        }
    }

    CheckBox Check(string title, bool value, Action<bool> set)
    {
        var c = new CheckBox { Content = title, IsChecked = value };
        c.IsCheckedChanged += (_, _) =>
        {
            try
            {
                set(c.IsChecked == true);
                Save();
            }
            catch (Exception ex)
            {
                Report(ex);
            }
        };
        return c;
    }

    void Profiles()
    {
        Add(
            Check(
                L.T("Match account, queue and assigned position automatically"),
                prefs.MatchProfile,
                b => prefs.MatchProfile = b
            )
        );
        var p = Editing;
        var modes = Modes.Names.ToDictionary();
        if (!modes.ContainsKey(p.Queue))
            modes[p.Queue] = p.Queue;
        var queue = Choice(modes.Values, modes[p.Queue]);
        var queueSearch = Input(L.T("Filter queues"));
        queueSearch.TextChanged += (_, _) =>
        {
            queue.ItemsSource = modes
                .Values.Where(v =>
                    L.T(v).Contains(Val(queueSearch), StringComparison.OrdinalIgnoreCase)
                )
                .ToArray();
            queue.SelectedIndex = queue.ItemCount > 0 ? 0 : -1;
        };
        var roles = Modes.Roles.ToDictionary();
        roles[""] = "All role tabs";
        if (!roles.ContainsKey(p.Role))
            roles[p.Role] = p.Role;
        var role = Choice(roles.Values, roles[p.Role]);
        var known = Choice(
            prefs.Accounts.Append("Shared").Distinct(),
            p.Account == "" ? "Shared" : p.Account,
            185,
            v => v == "Shared" ? L.T(v) : v
        );
        TextBox name = Input(L.T("Profile name"), p.Name),
            account = Input(L.T("Game name#tag"), p.Account),
            bans = Input(L.T("Bans"), p.Bans, 320);
        known.SelectionChanged += (_, _) =>
            account.Text = Chosen(known) == "Shared" ? "" : Chosen(known);
        var alerts = new CheckBox
        {
            Content = L.T("Alerts for this profile"),
            IsChecked = p.Alerts,
        };
        void Commit(bool copy)
        {
            string n = Val(name);
            if (queue.SelectedIndex < 0)
            {
                notice.Text = L.T("Select a queue");
                return;
            }
            if (
                n == ""
                || prefs.Profiles.Any(x =>
                    (x != p || copy) && x.Name.Equals(n, StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                notice.Text = L.T("Enter a unique profile name");
                return;
            }
            var edit = new Profile(
                n,
                Val(account),
                modes.First(x => x.Value == Chosen(queue)).Key,
                roles.First(x => x.Value == Chosen(role)).Key,
                Val(bans),
                alerts.IsChecked == true
            )
            {
                Pool = [.. p.Pool],
                Positions = p.Copy().Positions,
                RoleBans = p.Copy().RoleBans,
            };
            if (copy)
                prefs.Profiles.Add(edit);
            else
                prefs.Profiles[prefs.Profiles.IndexOf(p)] = edit;
            prefs.Active = n;
            Save();
            Navigate(section);
        }
        Add(
            Row(
                prefs
                    .Profiles.Select(x => Btn((p == x ? "✓  " : "") + x.Name, () =>
                        {
                            prefs.Active = x.Name;
                            Save();
                            Navigate(section);
                        }))
                    .ToArray()
            ),
            Card(
                Text(L.T("Profile details"), 19),
                Text(
                    L.T(
                        "Choose All role tabs to manage a whole queue. A position filter confines the entire profile to one assigned role."
                    ),
                    13
                ),
                Row(
                    Col(Text(L.T("Name")), name),
                    Col(Text(L.T("Saved accounts")), known),
                    Col(Text(L.T("Riot ID")), account),
                    Col(Text(L.T("Queue")), queueSearch, queue),
                    Col(Text(L.T("Position filter")), role)
                ),
                Row(bans, alerts),
                Row(
                    Btn(L.T("Save"), () => Commit(false)),
                    Btn(L.T("Save as new"), () => Commit(true)),
                    Btn(L.T("Remove profile"), () =>
                    {
                        if (prefs.Profiles.Count <= 1)
                            return;
                        prefs.Profiles.Remove(p);
                        prefs.Active = prefs.Profiles[0].Name;
                        Save();
                        Navigate(section);
                    })
                )
            ),
            Row(
                Btn(L.T("Export profiles"), () => Transfer(false)),
                Btn(L.T("Import profiles"), () => Transfer(true))
            ),
            Text(
                L.T(
                    "Import merges new names only. Export includes Riot IDs and loadouts. Keep this view off stream."
                ),
                13
            )
        );
    }

    async void Transfer(bool import)
    {
        try
        {
            if (import)
            {
                var file = (
                    await StorageProvider.OpenFilePickerAsync(new() { AllowMultiple = false })
                ).FirstOrDefault();
                if (file == null)
                    return;
                using var reader = new StreamReader(await file.OpenReadAsync());
                var list = Preferences.Parse(await reader.ReadToEndAsync()).Profiles;
                prefs.Profiles.AddRange(
                    list.Where(x =>
                        !prefs.Profiles.Any(y =>
                            y.Name.Equals(x.Name, StringComparison.OrdinalIgnoreCase)
                        )
                    )
                );
                Save();
                Navigate(section);
            }
            else
            {
                var file = await StorageProvider.SaveFilePickerAsync(
                    new() { SuggestedFileName = "recall-profiles.json" }
                );
                if (file == null)
                    return;
                await using var stream = await file.OpenWriteAsync();
                stream.SetLength(0);
                await JsonSerializer.SerializeAsync(
                    stream,
                    new Preferences { Active = prefs.Active, Profiles = prefs.Profiles },
                    Preferences.Format
                );
            }
        }
        catch (Exception e)
        {
            Report(e);
        }
    }
}
