using System.Text.Json.Nodes;

namespace Recall;

public record GameDetails(
    int Seconds = 0,
    int Kills = 0,
    int Deaths = 0,
    int Assists = 0,
    int Cs = 0,
    int Damage = 0,
    int Taken = 0,
    int Gold = 0,
    int[]? Items = null,
    string Runes = "",
    string Spells = "",
    string Notes = "",
    string Duo = "",
    string[]? Augments = null
)
{
    public static GameDetails? Decode(JsonNode? game, JsonNode? player)
    {
        if (player?["stats"] is not JsonObject s)
            return null;
        int Field(params string[] keys) =>
            keys.Select(k => s[k]).FirstOrDefault(x => x != null).Num();
        return new(
            (game?["gameLength"]).Num(),
            Field("CHAMPIONS_KILLED", "kills"),
            Field("NUM_DEATHS", "deaths"),
            Field("ASSISTS", "assists"),
            Field("MINIONS_KILLED", "totalMinionsKilled")
                + Field("NEUTRAL_MINIONS_KILLED", "neutralMinionsKilled"),
            Field("TOTAL_DAMAGE_DEALT_TO_CHAMPIONS", "totalDamageDealtToChampions"),
            Field("TOTAL_DAMAGE_TAKEN", "totalDamageTaken"),
            Field("GOLD_EARNED", "goldEarned"),
            player["items"].List().Select(i => i.Num()).Where(i => i > 0).ToArray()
        );
    }

    public string Line =>
        $"{Seconds / 60}:{Seconds % 60:00}  ·  {Kills}/{Deaths}/{Assists}  ·  {Cs} CS ({(Seconds > 0 ? Cs * 60.0 / Seconds : 0):0.0}/min)  ·  {Damage:N0} {L.T("dealt")}  /  {Taken:N0} {L.T("taken")}  ·  {Gold:N0} {L.T("gold")}";
}
