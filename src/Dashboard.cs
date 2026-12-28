using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;

namespace Recall;

public partial class Shell
{
    static readonly IBrush gold = Brush.Parse("#E9CA8C");
    static readonly Lazy<Bitmap> landscape = new(() =>
        new Bitmap(Path.Combine(AppContext.BaseDirectory, "valley.jpg"))
    );
    WrapPanel portraits = new();
    readonly StackPanel lineup = Col();
    readonly ScrollViewer scroll = new();
    string portraitKey = "";
    public event Action? LanguageChanged;

    static Expander Fold(string title, params Control[] controls) =>
        new()
        {
            Header = Text(L.T(title), 16),
            Content = Col(controls),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };

    static TextBlock Eyebrow(string s) =>
        new()
        {
            Text = L.T(s),
            Foreground = gold,
            FontSize = 11,
            LetterSpacing = 1.8,
            FontWeight = FontWeight.Bold,
        };

    static PathIcon Glyph(string path) =>
        new()
        {
            Data = StreamGeometry.Parse(path),
            Width = 17,
            Height = 17,
            Foreground = gold,
        };

    public void SetLanguage(string code)
    {
        var reopen = widget != null;
        widget?.Close();
        prefs.Language = code;
        L.Use(code);
        Rail();
        Navigate(section);
        Save();
        LanguageChanged?.Invoke();
        if (reopen)
            Compact();
    }

    void Rail()
    {
        nav.Children.Clear();
        Title = L.T("Recall  /  League companion");
        auto.OnContent = L.T("Auto-accept on");
        auto.OffContent = L.T("Auto-accept off");
        var brand = Text("R E C A L L", 22);
        brand.Foreground = gold;
        brand.FontFamily = new FontFamily("Georgia, DejaVu Serif");
        nav.Children.Add(
            Row(
                Glyph("M12 0L22 12 12 24 2 12Z M12 5L6 12 12 19 18 12Z M12 8L15 12 12 16 9 12Z"),
                brand
            )
        );
        status.Foreground = mint;
        nav.Children.Add(status);
        nav.Children.Add(auto);
        void Group(string name)
        {
            var heading = Eyebrow(name);
            heading.Margin = new(10, 10, 0, 3);
            nav.Children.Add(heading);
        }
        void Link(string name, string path)
        {
            var button = Btn(name, () => Navigate(name));
            button.Tag = name;
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            var label = Text(L.T(name), 14);
            button.Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 12,
                Children = { Glyph(path), label },
            };
            button.Padding = new(11, 7);
            button.BorderThickness = new(2, 0, 0, 0);
            nav.Children.Add(button);
        }
        Group("PLAY");
        Link("Overview", "M2 11L12 2 22 11V22H15V14H9V22H2Z");
        Link("Champion pool", "M1 2L12 5 23 2V11Q22 18 12 24Q2 18 1 11Z M12 8L5 6V11L12 20Z");
        Link("Ready checks", "M1 12L4 9 10 15 20 4 23 7 10 21Z");
        Link("Live draft", "M0 0L6 2 22 19 19 22 2 6Z M24 0L18 2 2 19 5 22 22 6Z");
        Link("Mayhem", "M14 0L2 14H10L7 24 22 9H13Z");
        Group("COLLECTION");
        Link("Profiles", "M12 0A5 5 0 1 0 12.1 0 M1 23Q1 12 12 12Q23 12 23 23Z");
        Link("Tier list", "M0 6L12 0 24 6 12 12Z M0 11L12 17 24 11V15L12 21 0 15Z");
        Link("Statistics", "M0 22V13H6V22Z M9 22V2H15V22Z M18 22V8H24V22Z");
        Group("SYSTEM");
        Link("Notifications", "M2 18L5 14V9Q5 1 12 1Q19 1 19 9V14L22 18Z M9 20H15L12 24Z");
        Link(
            "Stream & settings",
            "M0 4H5V1H9V4H24V7H9V10H5V7H0Z M0 16H15V13H19V16H24V19H19V22H15V19H0Z"
        );
        Link("Diagnostics", "M0 11H6L10 0 15 16 18 11H24V14H20L14 24 10 9 8 14H0Z");
        var language = Choice(
            L.Languages.Keys,
            prefs.Language != null && L.Languages.ContainsKey(prefs.Language)
                ? prefs.Language
                : "auto",
            190,
            k => L.T(L.Languages[k])
        );
        language.Margin = new(0, 9, 0, 0);
        language.SelectionChanged += (_, _) =>
        {
            if (language.SelectedItem is string selected && selected != prefs.Language)
                SetLanguage(selected);
        };
        nav.Children.Add(language);
        nav.Children.Add(notice);
    }

    void Dashboard()
    {
        phase.FontFamily = new FontFamily(
            "Georgia, Microsoft YaHei UI, DejaVu Serif, Noto Sans CJK SC"
        );
        phase.Foreground = Brush.Parse("#FFF2D7");
        details.Foreground = Brushes.White;
        var draft = Btn(L.T("Live draft"), () => Navigate("Live draft"));
        draft.Background = Brush.Parse("#07565D");
        draft.BorderBrush = mint;
        var info = Col(
            Eyebrow("CLIENT   /   LIVE"),
            phase,
            details,
            Row(draft, Btn(L.T("Ready checks"), () => Navigate("Ready checks")))
        );
        info.VerticalAlignment = VerticalAlignment.Center;
        info.Margin = new(30, 24);
        var grid = new Grid { MinHeight = 236, ColumnDefinitions = new("3*,2*") };
        grid.Children.Add(info);
        Add(
            new ThemeVariantScope
            {
                RequestedThemeVariant = ThemeVariant.Dark,
                Child = new Border
                {
                    Background = new ImageBrush(landscape.Value)
                    {
                        Stretch = Stretch.UniformToFill,
                    },
                    BorderBrush = gold,
                    BorderThickness = new(1),
                    Child = grid,
                },
            }
        );
        var cards = new Grid { ColumnDefinitions = new("*,1.25*"), ColumnSpacing = 16 };
        portraits = new();
        portraitKey = "";
        var sessionCard = Card(
            Text(L.T("THIS SESSION"), 13),
            summary,
            Btn(L.T("Statistics"), () => Navigate("Statistics"))
        );
        var profile = Card(
            Text(L.T("ACTIVE PROFILE"), 13),
            active,
            portraits,
            Row(
                Btn(L.T("Champion pool"), () => Navigate("Champion pool")),
                Btn(L.T("Profiles"), () => Navigate("Profiles"))
            )
        );
        Grid.SetColumn(profile, 1);
        cards.Children.Add(sessionCard);
        cards.Children.Add(profile);
        lineup.Children.Clear();
        lineup.Children.Add(Card(Text(L.T("YOUR TEAM"), 13), team, Text(L.T("BENCH"), 13), bench));
        Add(cards, lineup);
        Draw();
    }
}
