using System.Globalization;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;

namespace Recall;

// Keep all client events, saved names and IDs canonical. Translate only at display time.
public static class L
{
    public static readonly Dictionary<string, string> Languages = new()
    {
        ["auto"] = "System",
        ["en"] = "English",
        ["pt-BR"] = "Português (Brasil)",
        ["zh-CN"] = "简体中文",
        ["es-ES"] = "Español",
    };
    static readonly CultureInfo system = CultureInfo.CurrentUICulture;
    static Dictionary<string, string> ui = new(),
        game = new();

    public static string Resolve(string? choice) =>
        (choice == "auto" ? system.Name : choice)?.Split('-')[0] switch
        {
            "pt" => "pt-BR",
            "zh" => "zh-CN",
            "es" => "es-ES",
            _ => "en",
        };

    static Dictionary<string, string> Read(string name)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Locales", name + ".json"))
            ) ?? new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public static void Use(string choice)
    {
        var code = Resolve(choice);
        ui = Read(code);
        game = code == "en" ? new() : Read(code + ".game");
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture =
            choice == "auto" ? system : CultureInfo.GetCultureInfo(code);
    }

    public static string T(string? s) => s == null ? "" : ui.GetValueOrDefault(s, s);

    public static string Game(string kind, int id, string fallback) =>
        game.GetValueOrDefault($"{kind}:{id}", fallback);

    public static string Hero(string s) =>
        game.Count == 0 ? s : Game("champion", Reference.Id(s), s);

    public static string Team(string s) => string.Join(" → ", s.Split(" → ").Select(part => string.Join(", ", part.Split(", ").Select(Hero))));

    public static string Aug(string s) =>
        Reference.Current.Effects.TryGetValue(s, out var e) ? Game("augment", e.Id, s) : s;

    public static string Spell(int id) => Game("summoner", id, Reference.Current.Spell(id));

    public static string Item(int id) => Game("item", id, Reference.Current.Item(id));

    public static string Role(string role) =>
        role == "" ? "" : T(Modes.Roles.GetValueOrDefault(role.ToUpperInvariant(), role));

    public static string Rank(string s) => string.Join(" ", s.Split(" ").Select(T));

    public static string Event(string s)
    {
        if (ui.ContainsKey(s))
            return T(s);
        const string bench = " is on the bench";
        if (s.EndsWith(bench, StringComparison.Ordinal))
            return Hero(s[..^bench.Length]) + " · " + T("on the bench");
        if (s.Contains(" · Added "))
            return s.Replace(" · Added ", " · " + T("Added") + " ")
                .Replace(" · Removed ", " · " + T("Removed") + " ");
        var parts = s.Split(" · ", 2);
        if (parts.Length == 1)
            return T(s);
        return T(parts[0])
            + " · "
            + (
                parts[0] == "Match found"
                    ? parts[1].Replace(" in queue", " " + T("in queue"))
                    : Role(parts[1])
            );
    }

    public static FuncDataTemplate<string> Template(Func<string, string> label) =>
        new(
            (s, _) =>
                new TextBlock
                {
                    Text = label(s ?? ""),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                }
        );
}
