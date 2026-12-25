using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Recall;

public record Effect(int Id, int Rarity, string Icon, string Text)
{
    public string Grade =>
        Rarity switch
        {
            0 => "Silver",
            1 => "Gold",
            2 => "Prismatic",
            _ => "Unknown",
        };
}

public record Reference(
    string Version,
    Dictionary<int, string> Items,
    Dictionary<int, string[]> Spells,
    Dictionary<int, string> Skins,
    Dictionary<string, Effect> Effects
)
{
    public Dictionary<string, string[]>? Champions { get; init; }
    public static Reference Current { get; private set; } =
        JsonSerializer.Deserialize<Reference>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "reference.json"))
        )!;

    public string Spell(int id) => Spells.GetValueOrDefault(id)?[0] ?? "—";

    public string Item(int id) => Items.GetValueOrDefault(id, "#" + id);

    public static int Id(string name) =>
        int.TryParse(Catalog.Heroes.FirstOrDefault(x => x.Value[0] == name).Key, out var id)
            ? id
            : 0;

    static readonly HttpClient web = new() { Timeout = TimeSpan.FromSeconds(40) };

    static async Task<JsonNode> Get(string uri) =>
        JsonNode.Parse(await web.GetByteArrayAsync(uri)) ?? throw new InvalidDataException();

    static void Install(Reference next)
    {
        if (
            next.Champions is not { Count: > 150 }
            || next.Spells.Count < 6
            || next.Skins.Count < 1000
            || next.Effects.Count < 100
            || next.Items.Count < 100
            || !Regex.IsMatch(next.Version, @"^\d+\.\d+\.\d+$")
        )
            throw new InvalidDataException();
        Catalog.Heroes = next.Champions;
        Current = next;
    }

    public static void Load(Store store)
    {
        try
        {
            if (File.Exists(store.PathFor("catalog.json")))
                Install(
                    JsonSerializer.Deserialize<Reference>(
                        File.ReadAllText(store.PathFor("catalog.json"))
                    )!
                );
        }
        catch
        {
            store.Warning = "Using bundled game data. Cached catalogue unreadable.";
        }
    }

    public static async Task<string> Update(Store store, string clientPatch)
    {
        var versions = (await Get("https://ddragon.leagueoflegends.com/api/versions.json"))
            .List()
            .Select(x => x.ToString());
        var patch = Regex.Match(clientPatch, @"^\d+\.\d+").Value;
        var version = versions.FirstOrDefault(x =>
            Regex.IsMatch(x, @"^\d+\.\d+\.\d+$") && (patch == "" || x.StartsWith(patch + "."))
        );
        if (version == null)
            return "No matching patch · keeping current data";
        if (Current.Version == version)
            return "Up to date · " + version;
        var cdn = $"https://ddragon.leagueoflegends.com/cdn/{version}/data/en_US/";
        var community =
            "https://raw.communitydragon.org/" + version[..version.LastIndexOf('.')] + "/";
        var heroes = (await Get(cdn + "champion.json"))["data"]!
            .AsObject()
            .Select(x => x.Value!)
            .ToDictionary(
                x => x["key"]!.ToString(),
                x =>
                    new[] { x["name"]!.ToString(), x["id"]!.ToString() }
                        .Concat(x["tags"].List().Select(t => t.ToString()))
                        .ToArray()
            );
        var items = (await Get(cdn + "item.json"))["data"]!
            .AsObject()
            .Where(x => (x.Value?["gold"]?["purchasable"]).Yes())
            .ToDictionary(x => int.Parse(x.Key), x => x.Value!["name"]!.ToString());
        var spells = (await Get(cdn + "summoner.json"))["data"]!
            .AsObject()
            .Select(x => x.Value!)
            .ToDictionary(
                x => x["key"].Num(),
                x => new[] { x["name"]!.ToString(), x["id"]!.ToString() }
            );
        var skins = (
            await Get(community + "plugins/rcp-be-lol-game-data/global/default/v1/skins.json")
        )
            .AsObject()
            .ToDictionary(x => int.Parse(x.Key), x => x.Value!["name"]!.ToString());
        var kiwi = await Get(community + "game/maps/modespecificdata/kiwi.bin.json");
        var lang = (await Get(community + "game/en_us/data/menu/en_us/lol.stringtable.json"))[
            "entries"
        ]!;
        Dictionary<string, Effect> effects = [];
        foreach (
            var a in kiwi.AsObject()
                .Select(x => x.Value)
                .OfType<JsonObject>()
                .Where(a => a["__type"]?.ToString() == "AugmentData")
        )
        {
            string Translate(string key) =>
                lang[a[key]?.ToString().ToLowerInvariant() ?? ""]?.ToString() ?? "";
            var name = Translate("NameTra");
            var desc = Translate("AugmentTooltipTra");
            if (desc == "")
                desc = Translate("DescriptionTra");
            if (name == "" || desc == "")
                continue;
            var clean = Regex.Replace(
                Regex.Replace(desc, @"@[^@]+@", "…"),
                @"<[^>]+>|%i:[^%]+%",
                " "
            );
            effects[name] = new(
                a["AugmentPlatformId"].Num(),
                a["rarity"].Num(),
                a["AugmentSmallIconPath"]?.ToString().ToLowerInvariant().Replace(".tex", ".png")
                    ?? "",
                clean
            );
        }
        var next = new Reference(version, items, spells, skins, effects) { Champions = heroes };
        var changed = effects.Keys.Except(Current.Effects.Keys).ToArray();
        var gone = Current.Effects.Keys.Except(effects.Keys).ToArray();
        var file = store.PathFor("catalog.json");
        await File.WriteAllTextAsync(file + ".tmp", JsonSerializer.Serialize(next));
        Install(next);
        File.Move(file + ".tmp", file, true);
        string delta =
            $"{version} · Added {string.Join(", ", changed)} · Removed {string.Join(", ", gone)}";
        File.WriteAllText(store.PathFor("patch.txt"), delta);
        return delta;
    }
}
