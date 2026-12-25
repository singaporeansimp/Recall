using System.Security.Cryptography;
using System.Text;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace Recall;

public partial class Shell
{
    string editRole = "";
    string edited = "";
    string variant = "";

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

    Control RoleTabs()
    {
        return Row(
            Modes
                .Roles.Select(x => Btn((editRole == x.Key ? "✓ " : "") + L.T(x.Value), () =>
                    {
                        editRole = x.Key;
                        edited = variant = "";
                        Navigate(section);
                    }))
                .ToArray()
        );
    }

    static string Ordered(string[] names) => string.Join(" → ", names);

    void Pool()
    {
        var p = Editing;
        var list = p.For(editRole, true);
        var data = Reference.Current;
        var gear = session.Current.Gear ?? Inventory.Empty;
        var heroes = Catalog.Heroes.Values.Select(v => v[0]).Order().ToArray();
        var search = Input(L.T("Find champion"));
        var champ = Picker(edited == "" ? null : edited);
        var bans = p.RoleBans.GetValueOrDefault(editRole, []).ToList();
        var ban = Picker();
        void Bans()
        {
            p.RoleBans[editRole] = bans.ToArray();
            Save();
            Navigate(section);
        }
        Add(
            Text(
                L.T("Editing   /   ")
                    + p.Name
                    + "  ·  "
                    + L.T("Live")
                    + " / "
                    + (prefs.Streamer ? L.T("Hidden") : prefs.Select(session.Current).Name),
                16
            ),
            RoleTabs(),
            Text(
                L.T(
                    "Empty role tabs use Fallback. Your first saved variant for each champion is the live default."
                ),
                13
            ),
            Fold(
                "Ban priority",
                Text(
                    bans.Count > 0
                        ? Ordered(bans.Select(L.Hero).ToArray())
                        : L.T("Default   ·   ") + L.Team(p.Bans)
                ),
                Row(ban, Btn(L.T("Add ban"), () =>
                    {
                        var n = Chosen(ban);
                        if (n != "" && !bans.Contains(n))
                        {
                            bans.Add(n);
                            Bans();
                        }
                    }), Btn(L.T("Undo last"), () =>
                    {
                        if (bans.Count > 0)
                        {
                            bans.RemoveAt(bans.Count - 1);
                            Bans();
                        }
                    }))
            )
        );
        var editor = Col();
        void Load()
        {
            editor.Children.Clear();
            var hero = Chosen(champ);
            if (hero == "")
                return;
            var id = Reference.Id(hero);
            var variants = list.Where(x => x.Champion == hero).ToArray();
            var c = variants.FirstOrDefault(x => x.Variant == variant)
                ?? variants.FirstOrDefault()
                ?? new Loadout(hero);
            var title = Input(L.T("Variant"), c.Variant);
            var conditions = Input(L.T("When to use"), c.Conditions, 340);
            var tier = Choice(["S+", "S", "A", "B", "C", "D"], c.Tier, 95);
            var runes = gear.Pages.ToDictionary(x => x.Key, x => x.Value + " · " + x.Key);
            runes[0] = c.RuneId == 0 && c.Runes != "" ? c.Runes : "No preference";
            if (c.RuneId != 0)
                runes.TryAdd(c.RuneId, c.Runes + " · " + c.RuneId);
            var rune = Choice(runes.Values, runes[c.RuneId], 245);
            var spells = data.Spells.ToDictionary(
                x => x.Key,
                x => L.Game("summoner", x.Key, x.Value[0]) + " · " + x.Key
            );
            spells[0] = "No preference";
            ComboBox Spell(int slot) =>
                Choice(spells.Values, spells.GetValueOrDefault(slot, spells[0]));
            var d = Spell(c.D);
            var f = Spell(c.F);
            int SpellId(ComboBox b) => spells.First(x => x.Value == Chosen(b)).Key;
            var spellIcons = Row();
            void Icons()
            {
                spellIcons.Children.Clear();
                foreach (var box in new[] { d, f })
                    if (data.Spells.TryGetValue(SpellId(box), out var v))
                        spellIcons.Children.Add(Art(Cdn("spell/" + v[1]), 36));
            }
            d.SelectionChanged += (_, _) => Icons();
            f.SelectionChanged += (_, _) => Icons();
            Icons();
            var skin = c.SkinId;
            var gallery = Row();
            var selected = Text(
                L.T("Skin   /   ")
                    + (
                        skin == 0
                            ? c.Skin
                            : L.Game("skin", skin, data.Skins.GetValueOrDefault(skin, c.Skin))
                    )
            );
            foreach (
                var kv in data.Skins.Where(x =>
                    x.Key / 1000 == id
                    && (x.Key % 1000 == 0 || gear.Skins.Contains(x.Key) || x.Key == skin)
                )
            )
            {
                var slug = Catalog.Heroes[id.ToString()][1];
                gallery.Children.Add(
                    Col(
                        Art(
                            $"https://ddragon.leagueoflegends.com/cdn/img/champion/loading/{slug}_{kv.Key % 1000}.jpg",
                            112,
                            70
                        ),
                        Btn(L.Game("skin", kv.Key, kv.Value), () =>
                        {
                            skin = kv.Key;
                            selected.Text = L.T("Skin   /   ") + L.Game("skin", kv.Key, kv.Value);
                        })
                    )
                );
            }
            var build = Input(L.T("Build notes"), c.Build, 345);
            var combo = Input(L.T("Augment notes"), c.Combos, 345);
            var items = (c.Items ?? []).ToList();
            var augments = (c.Augments ?? []).ToList();
            var chosenItems = Row();
            var chosenEffects = Row();
            void Render()
            {
                chosenItems.Children.Clear();
                chosenEffects.Children.Clear();
                foreach (var i in items)
                    chosenItems.Children.Add(
                        Col(Art(Cdn("item/" + i), 35), Btn(L.Item(i) + " ×", () =>
                            {
                                items.Remove(i);
                                Render();
                            }))
                    );
                foreach (var a in augments)
                    chosenEffects.Children.Add(Btn(L.Aug(a) + " ×", () =>
                        {
                            augments.Remove(a);
                            Render();
                        }));
            }
            Render();
            Control Search(string hint, string[] options, Action<string> push)
            {
                var box = Input(L.T(hint));
                var select = Choice(options, options.First(), 255, L.Aug);
                box.TextChanged += (_, _) =>
                {
                    select.ItemsSource = options
                        .Where(x =>
                            (x + " " + L.Aug(x)).Contains(
                                Val(box),
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        .ToArray();
                    select.SelectedIndex = select.ItemCount > 0 ? 0 : -1;
                };
                return Row(box, select, Btn(L.T("Add"), () =>
                    {
                        if (Chosen(select) != "")
                        {
                            push(Chosen(select));
                            Render();
                        }
                    }));
            }
            var labels = data.Items.ToDictionary(x => L.Item(x.Key) + " · " + x.Key, x => x.Key);
            void Commit()
            {
                var n = Val(title);
                if (n == "" || SpellId(d) > 0 && SpellId(d) == SpellId(f))
                {
                    notice.Text = L.T("Name the variant and choose distinct spells");
                    return;
                }
                var page = runes.First(x => x.Value == Chosen(rune)).Key;
                var entry = new Loadout(
                    hero,
                    page == 0
                        ? (c.RuneId == 0 ? c.Runes : "")
                        : gear.Pages.GetValueOrDefault(page, c.Runes),
                    SpellId(d) + SpellId(f) == 0
                        ? (c.D + c.F == 0 ? c.Spells : "")
                        : data.Spell(SpellId(d)) + " / " + data.Spell(SpellId(f)),
                    skin == 0 ? "" : data.Skins.GetValueOrDefault(skin, c.Skin),
                    Val(build),
                    Chosen(tier),
                    Val(combo),
                    n,
                    id,
                    page,
                    SpellId(d),
                    SpellId(f),
                    skin,
                    items.ToArray(),
                    augments.ToArray(),
                    Val(conditions)
                );
                int index = list.FindIndex(x =>
                    x.Champion == hero && x.Variant.Equals(n, StringComparison.OrdinalIgnoreCase)
                );
                if (index < 0)
                    list.Add(entry);
                else
                    list[index] = entry;
                edited = hero;
                variant = n;
                Save();
                Navigate(section);
            }
            editor.Children.Add(
                Card(
                    Row(Art(Face(hero), 55), Text(L.Hero(hero), 21), tier),
                    Row(
                        variants
                            .Select(x => Btn(x.Variant, () =>
                                {
                                    variant = x.Variant;
                                    Load();
                                }))
                            .ToArray()
                    ),
                    Text(
                        L.T(
                            "Use a new variant name to save another setup. Existing names update in place."
                        ),
                        13
                    ),
                    Row(title, conditions),
                    Row(
                        Col(Text(L.T("Rune page")), rune),
                        Col(Text("D"), d),
                        Col(Text("F"), f),
                        spellIcons
                    ),
                    Text(
                        L.T("Live inventory   ·   ")
                            + gear.Pages.Count
                            + " "
                            + L.T("pages")
                            + " · "
                            + gear.Skins.Count
                            + " "
                            + L.T("skins reported. Reopen after connecting. Legacy reminders:")
                            + " "
                            + string.Join(
                                " / ",
                                new[] { c.Runes, c.Spells, c.Skin }.Where(x => x != "")
                            ),
                        13
                    ),
                    Fold("Skin", Row(selected, Btn(L.T("Clear skin"), () =>
                            {
                                skin = 0;
                                selected.Text = L.T("No preference");
                            })), gallery),
                    Fold("Build & augments", Search("Find item", labels.Keys.Order().ToArray(), s =>
                        {
                            if (items.Count < 6)
                                items.Add(labels[s]);
                        }), chosenItems, Search("Find augment", data.Effects.Keys.Order().ToArray(), s =>
                        {
                            if (!augments.Contains(s))
                                augments.Add(s);
                        }), chosenEffects, Row(build, combo)),
                    Btn(L.T("Save champion"), Commit)
                )
            );
        }
        champ.SelectionChanged += (_, _) =>
        {
            variant = "";
            Load();
        };
        var galleryPanel = Row();
        var browse = Fold(
            "Browse champions",
            new ScrollViewer { MaxHeight = 228, Content = galleryPanel }
        );
        champ.SelectionChanged += (_, _) =>
        {
            if (champ.SelectedIndex >= 0)
                browse.IsExpanded = false;
        };
        void Browse()
        {
            galleryPanel.Children.Clear();
            if (!browse.IsExpanded)
                return;
            foreach (var n in champ.ItemsSource!.Cast<string>())
            {
                var b = Btn(n, () => champ.SelectedItem = n);
                var portrait = Art(Face(n), 52);
                var initial = Text(L.Hero(n)[..1], 22);
                initial.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
                initial.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
                portrait.PropertyChanged += (_, e) =>
                {
                    if (e.Property == Image.SourceProperty)
                        initial.IsVisible = portrait.Source == null;
                };
                b.Content = Col(new Grid { Children = { initial, portrait } }, Text(L.Hero(n), 12));
                b.Width = 98;
                b.Padding = new(5);
                b.Margin = new(3);
                b.HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center;
                galleryPanel.Children.Add(b);
            }
        }
        browse.Expanded += (_, _) => Browse();
        search.TextChanged += (_, _) =>
        {
            champ.ItemsSource = heroes
                .Where(n =>
                    (n + " " + L.Hero(n)).Contains(Val(search), StringComparison.OrdinalIgnoreCase)
                )
                .ToArray();
            champ.SelectedIndex = -1;
            if (browse.IsExpanded)
                Browse();
            else
                browse.IsExpanded = true;
        };
        Add(Row(search, champ), browse, editor, Text(L.T("Priority   /   drag or use arrows"), 16));
        if (list.Count == 0 && edited == "")
            browse.IsExpanded = true;
        Load();
        var cards = Col();
        Add(cards);
        void Move(int a, int b)
        {
            if (b < 0 || b >= list.Count || a == b)
                return;
            var x = list[a];
            list.RemoveAt(a);
            list.Insert(b, x);
            Save();
            Navigate(section);
        }
        foreach (var x in list)
        {
            int i = list.IndexOf(x);
            var handle = Text("☰  " + (i + 1), 18);
            handle.PointerPressed += (_, e) => e.Pointer.Capture(handle);
            handle.PointerReleased += (_, e) =>
            {
                var point = e.GetPosition(cards);
                e.Pointer.Capture(null);
                Move(i, cards.Children.ToList().FindIndex(v => v.Bounds.Contains(point)));
            };
            cards.Children.Add(
                Card(
                    Row(
                        handle,
                        Art(Face(x.Champion), 36),
                        Btn(L.Hero(x.Champion) + " · " + x.Variant, () =>
                        {
                            edited = x.Champion;
                            variant = x.Variant;
                            Navigate(section);
                        }),
                        Text(x.Tier),
                        Btn("↑", () => Move(i, i - 1)),
                        Btn("↓", () => Move(i, i + 1)),
                        Btn(L.T("Remove"), () =>
                        {
                            list.Remove(x);
                            Save();
                            Navigate(section);
                        })
                    ),
                    Text(
                        string.Join(
                            "  ·  ",
                            new[]
                            {
                                x.Conditions,
                                x.Runes,
                                x.D + x.F == 0 ? x.Spells : L.Spell(x.D) + " / " + L.Spell(x.F),
                                L.Game("skin", x.SkinId, x.Skin),
                                x.Build,
                                x.Combos,
                            }.Where(y => y != "")
                        ),
                        13
                    )
                )
            );
        }
    }
}
