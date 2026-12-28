using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace Recall;

public partial class Shell
{
    string editRole = "TOP";


    static ComboBox Choice(
        IEnumerable<string> items,
        string value,
        int width = 185,
        Func<string, string>? label = null
    )
    {
        var options = items.Prepend(value).Distinct().ToArray();
        return new ComboBox
        {
            ItemTemplate = L.Template(label ?? L.T),
            ItemsSource = options,
            SelectedIndex = 0,
            Width = width,
        };
    }

    static string Chosen(ComboBox box) => box.SelectedItem?.ToString() ?? "";

    static string Cdn(string path) =>
        "https://ddragon.leagueoflegends.com/cdn/"
        + Reference.Current.Version
        + "/img/"
        + path
        + ".png";

    static string Face(string name) =>
        Cdn("champion/" + Catalog.Heroes.Values.FirstOrDefault(x => x[0] == name)?[1]);

    static readonly SemaphoreSlim slots = new(5);

    Image Art(string url, int size, int? width = null)
    {
        var view = new Image { Width = width ?? size, Height = size };
        view.AttachedToVisualTree += async (_, _) =>
        {
            if (
                view.Source != null
                || !OperatingSystem.IsWindows()
                || Avalonia.Application.Current?.ApplicationLifetime == null
            )
                return;
            await slots.WaitAsync();
            try
            {
                var file = store.PathFor(
                    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url))) + ".img"
                );
                if (!File.Exists(file))
                {
                    var bytes = await images.GetByteArrayAsync(url);
                    await File.WriteAllBytesAsync(file, bytes);
                }
                using var input = File.OpenRead(file);
                view.Source = Bitmap.DecodeToWidth(input, width ?? size);
            }
            catch
            { /* Always retain the text label if artwork is offline. */
            }
            finally
            {
                slots.Release();
            }
        };
        return view;
    }

    static string Ordered(string[] names) => string.Join(" → ", names);

    static Grid Columns(params Control[] cells)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions(string.Join(",", cells.Select(_ => "*"))),
            ColumnSpacing = 10,
        };
        for (int i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            grid.Children.Add(cells[i]);
        }
        return grid;
    }

    Control RoleTabs() => Columns(Modes.Roles.OrderBy(x => x.Key == "").Select(x =>
    {
        var b = Btn(L.T(x.Value), () =>
        {
            editRole = x.Key;
            Navigate(section);
        });
        b.Padding = new(2, 10);
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        b.HorizontalContentAlignment = HorizontalAlignment.Center;
        if (editRole == x.Key)
        {
            b.Background = Brush.Parse("#07565D");
            b.Foreground = Brushes.White;
            b.BorderBrush = mint;
            b.BorderThickness = new(1, 1, 1, 3);
        }
        return b;
    }).ToArray());

    Button ChampionButton(string current, Action<string> select)
    {
        var flyout = new Flyout();
        Button button = null!;
        button = Btn("", () =>
        {
            var filter = Input(L.T("Find champion"), width: 300);
            var results = Col();
            var scrollResults = new ScrollViewer { Content = results, Height = 285 };
            void Pick(string name)
            {
                flyout.Hide();
                select(name);
            }
            void Filter()
            {
                results.Children.Clear();
                scrollResults.Offset = default;
                var query = Val(filter);
                foreach (var name in Catalog.Heroes.Values.Select(v => v[0])
                    .Where(n => (n + " " + L.Hero(n)).Contains(query, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(L.Hero))
                {
                    var option = Btn(L.Hero(name), () => Pick(name));
                    option.HorizontalAlignment = HorizontalAlignment.Stretch;
                    option.Padding = new(10, 5);
                    option.BorderThickness = new(0);
                    results.Children.Add(option);
                }
            }
            filter.TextChanged += (_, _) => Filter();
            Filter();
            var contents = Col(filter, scrollResults);
            if (current != "")
                contents.Children.Add(Btn(L.T("Remove"), () => Pick("")));
            flyout.Content = contents;
            flyout.ShowAt(button);
            Avalonia.Threading.Dispatcher.UIThread.Post(() => filter.Focus());
        });

        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.Padding = new(8);
        var face = new Grid { Width = 40, Height = 40 };
        var mark = Text(current == "" ? "+" : L.Hero(current)[..1], 21);
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        mark.VerticalAlignment = VerticalAlignment.Center;
        face.Children.Add(mark);
        if (current != "")
            face.Children.Add(Art(Face(current), 40));
        var caption = Text(current == "" ? L.T("Select champion") : L.Hero(current), 14);
        caption.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(caption, 1);
        button.Content = new Grid
        {
            ColumnDefinitions = new("Auto,*"),
            ColumnSpacing = 8,
            Children = { face, caption },
        };
        return button;
    }

    void Pool()
    {
        var profile = Editing;
        var role = editRole;
        var data = Reference.Current;
        var pages = (session.Current.Gear ?? Inventory.Empty).Pages;
        var picks = profile.Choices(role);
        var bans = profile.BanSlots(role);
        var list = profile.For(role, true);
        void Assign(int i, string name, bool ban)
        {
            profile.Assign(role, i, name, ban);
            Save();
            Navigate(section);
        }

        Control Pick(int i, string title)
        {
            var champion = picks[i];
            var setup = list.Find(c => c.Champion == champion) ?? new Loadout(champion);
            void Update(Loadout next)
            {
                int index = list.IndexOf(setup);
                if (index < 0)
                    return;
                list[index] = setup = next;
                Save();
            }
            Control Spell(bool first)
            {
                int Current() => first ? setup.D : setup.F;
                int Other() => first ? setup.F : setup.D;
                var key = first ? "D" : "F";
                var flyout = new Flyout();
                var icon = new Grid { Width = 28, Height = 28 };
                var caption = Text("", 13);
                caption.VerticalAlignment = VerticalAlignment.Center;
                Button button = null!;
                button = Btn("", Open);
                button.Name = $"Spell{key}{i}";
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
                button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                button.Padding = new(6, 4);
                button.IsEnabled = champion != "";
                var label = Text(key, 14);
                label.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(icon, 1);
                Grid.SetColumn(caption, 2);
                button.Content = new Grid
                {
                    ColumnDefinitions = new("15,28,*"),
                    ColumnSpacing = 6,
                    Children = { label, icon, caption },
                };
                Avalonia.Controls.Primitives.FlyoutBase.SetAttachedFlyout(button, flyout);

                Control Picture(int id)
                {
                    if (data.Spells.TryGetValue(id, out var info) && info.Length > 1)
                        return Art(Cdn("spell/" + info[1]), 28);
                    return Text("+", 18);
                }

                void Render()
                {
                    var id = SpellChoices.Canonical(Current());
                    icon.Children.Clear();
                    icon.Children.Add(Picture(id));
                    caption.Text = id == 0 ? "—" : L.Spell(id);
                }

                void Choose(int value)
                {
                    flyout.Hide();
                    if (value == Current() || !SpellChoices.Allowed(value, Other()))
                        return;
                    int d = first ? value : setup.D;
                    int f = first ? setup.F : value;
                    Update(setup with
                    {
                        D = d,
                        F = f,
                        Spells = d + f == 0 ? "" : data.Spell(d) + " / " + data.Spell(f),
                    });
                    Render();
                }

                Button Option(int id)
                {
                    var option = Btn("", () => Choose(id));
                    option.Tag = id;
                    option.IsEnabled = SpellChoices.Allowed(id, Other());
                    option.Padding = new(4);
                    option.HorizontalAlignment = HorizontalAlignment.Stretch;
                    option.HorizontalContentAlignment = HorizontalAlignment.Center;
                    if (id == SpellChoices.Canonical(Current()))
                        option.BorderBrush = mint;
                    var text = Text(L.Spell(id), 13);
                    text.TextAlignment = TextAlignment.Center;
                    option.Content = Col(Picture(id), text);
                    return option;
                }

                void Open()
                {
                    var panel = Col();
                    panel.Width = 354;
                    foreach (var row in SpellChoices.Options(data).Chunk(3))
                        panel.Children.Add(Columns(row.Select(Option).ToArray()));
                    var clear = Btn(L.T("No preference"), () => Choose(0));
                    clear.HorizontalAlignment = HorizontalAlignment.Stretch;
                    clear.HorizontalContentAlignment = HorizontalAlignment.Center;
                    panel.Children.Add(clear);
                    flyout.Content = panel;
                    flyout.ShowAt(button);
                }

                Render();
                return button;
            }

            var rune = Choice(
                pages.Keys.Prepend(0L).Select(n => n.ToString()),
                setup.RuneId.ToString(),
                label: k => long.TryParse(k, out var page) && page != 0
                    ? pages.GetValueOrDefault(page, setup.Runes) : "—"
            );
            rune.Width = double.NaN;
            rune.HorizontalAlignment = HorizontalAlignment.Stretch;
            rune.IsEnabled = champion != "" && (pages.Count > 0 || setup.RuneId != 0);
            rune.SelectionChanged += (_, _) =>
            {
                if (long.TryParse(Chosen(rune), out var value))
                    Update(setup with
                    {
                        RuneId = value,
                        Runes = value == 0 ? "" : pages.GetValueOrDefault(value, setup.Runes),
                    });
            };
            var heading = Text(L.T(title), 18);
            if (!prefs.Light)
                heading.Foreground = gold;
            var card = Card(
                heading,
                ChampionButton(champion, n => Assign(i, n, false)),
                Spell(true),
                Spell(false),
                Text(L.T("Rune page"), 13),
                rune
            );
            card.Padding = new(12);
            return card;
        }

        Control Ban(int i, string title) =>
            Col(Text(L.T(title), 15), ChampionButton(bans[i], n => Assign(i, n, true)));

        Add(
            RoleTabs(),
            Columns(Pick(0, "1st choice"), Pick(1, "2nd choice"), Pick(2, "3rd choice")),
            Columns(Ban(0, "Primary ban"), Ban(1, "Backup ban"))
        );
        if (pages.Count == 0)
            Add(Text(L.T("Connect to League and reopen this page to load rune pages."), 13));
        if (prefs.Profiles.Count > 1 && !prefs.Streamer)
            Add(Text(L.T("Editing   /   ") + profile.Name, 13));
    }
}
