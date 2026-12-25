using System.Text.Json.Nodes;

namespace Recall;

public static class Nodes
{
    public static int Num(this JsonNode? n) => int.TryParse(n?.ToString(), out int i) ? i : 0;

    public static bool Yes(this JsonNode? n) => n?.ToString() is "true" or "True" or "1";

    public static IEnumerable<JsonNode> List(this JsonNode? n) =>
        (n as JsonArray)?.OfType<JsonNode>() ?? [];
}

public record Inventory(
    Dictionary<long, string> Pages,
    HashSet<int> Skins,
    long Current,
    string Patch
)
{
    public static Inventory Empty => new([], [], 0, "");

    public static Inventory Parse(JsonNode? pages, JsonNode? skins, string patch)
    {
        Dictionary<long, string> names = [];
        long active = 0;
        foreach (var page in pages.List())
        {
            if (!long.TryParse(page["id"]?.ToString(), out var id) || id <= 0)
                continue;
            names[id] = page["name"]?.ToString() ?? id.ToString();
            if (page["current"].Yes())
                active = id;
        }
        return new(
            names,
            skins
                .List()
                .Where(x =>
                    x["ownership"]?["owned"].Yes() == true || x["owned"].Yes() || x["isBase"].Yes()
                )
                .Select(x => x["id"].Num())
                .ToHashSet(),
            active,
            patch
        );
    }
}

public record DraftState(
    string[] Allies,
    string[] Enemies,
    string[] Banned,
    string[] Hovered,
    string Action,
    int Seconds,
    int Order,
    int D,
    int F,
    int Skin,
    string[] Pickable
)
{
    public DateTime Observed { get; } = DateTime.UtcNow;
    public int Remaining => Math.Max(0, Seconds - (int)(DateTime.UtcNow - Observed).TotalSeconds);

    public string Availability(string name) =>
        Banned.Contains(name) ? "Banned"
        : Enemies.Contains(name) ? "Enemy pick"
        : Allies.Contains(name) ? "Team pick"
        : Hovered.Contains(name) ? "Ally hovering"
        : Pickable.Length == 0 ? "Unconfirmed"
        : Pickable.Contains(name) ? "Available"
        : "Unavailable";

    public static DraftState? Parse(JsonNode? draft, JsonNode? me, JsonNode? pickable = null)
    {
        if (draft == null)
            return null;
        var team = draft["myTeam"].List();
        var acts = draft["actions"].List().SelectMany(a => a.List()).ToArray();
        var mine = acts.Where(a => me != null && a["actorCellId"].Num() == me["cellId"].Num());
        var action = mine.FirstOrDefault(a => a["isInProgress"].Yes() && !a["completed"].Yes());
        string[] Names(IEnumerable<JsonNode?> ids) =>
            ids.Select(Catalog.Name).Where(x => x != "" && !x.StartsWith('#')).Distinct().ToArray();
        var bans = draft["bans"];
        var order =
            Array.FindIndex(acts.Where(a => a["type"]?.ToString() == "pick").ToArray(), a =>
                me != null && a["actorCellId"].Num() == me["cellId"].Num()
            ) + 1;
        return new(
            Names(team.Select(x => x["championId"])),
            Names(draft["theirTeam"].List().Select(x => x["championId"])),
            Names(
                (bans?["myTeamBans"])
                    .List()
                    .Concat((bans?["theirTeamBans"]).List())
                    .Concat(
                        acts.Where(a => a["type"]?.ToString() == "ban" && a["completed"].Yes())
                            .Select(a => a["championId"])
                    )
            ),
            Names(team.Where(x => x != me).Select(x => x["championPickIntent"])),
            action?["type"]?.ToString() ?? draft["timer"]?["phase"]?.ToString() ?? "Waiting",
            (draft["timer"]?["adjustedTimeLeftInPhase"]).Num() / 1000,
            order,
            (me?["spell1Id"]).Num(),
            (me?["spell2Id"]).Num(),
            (me?["selectedSkinId"]).Num(),
            Names(pickable.List())
        );
    }
}
