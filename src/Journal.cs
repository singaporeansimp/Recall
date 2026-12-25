using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace Recall;

public static class Catalog
{
    static T Load<T>(string f) =>
        JsonSerializer.Deserialize<T>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, f + ".json"))
        )!;

    public static readonly Dictionary<string, string[]> Heroes = Load<Dictionary<string, string[]>>(
        "champions"
    );
    public static readonly Dictionary<string, string> Augments = Load<Dictionary<string, string>>(
        "augments"
    );

    public static string Name(JsonNode? id) =>
        id == null || id.ToString() == "0"
            ? ""
            : Heroes.GetValueOrDefault(id.ToString())?[0] ?? "#" + id;

    public static string[] Tags(string name) =>
        Heroes
            .Values.FirstOrDefault(v => v[0].Equals(name, StringComparison.OrdinalIgnoreCase))
            ?.Skip(2)
            .ToArray()
        ?? [];

    public static string Composition(string team)
    {
        var tags = team.Split(", ", StringSplitOptions.RemoveEmptyEntries).Select(Tags).ToArray();
        if (tags.Length == 0)
            return "Waiting for team picks";
        var groups = tags.SelectMany(x => x).GroupBy(x => x).Select(g => $"{g.Count()} {g.Key}");
        int magic = tags.Count(x => x.FirstOrDefault() == "Mage"),
            physical = tags.Count(x => x.FirstOrDefault() == "Marksman");
        return string.Join("  ·  ", groups)
            + $"\nRole proxy only    {physical} physical  /  {magic} magic  /  {tags.Length - magic - physical} unclassified";
    }

    public static string Guide(string tag) =>
        tag switch
        {
            "Marksman" =>
                "Repeated attacks · compare on-hit effects with attack speed, or critical strikes with Infinity Edge.",
            "Mage" =>
                "Spell burst · compare ability haste and spell critical strikes with an AP build.",
            "Tank" => "Front line · compare bonus health and resists with Heartsteel stacking.",
            "Support" =>
                "Utility · look for healing, shielding and ally triggers. Check ability cooldowns.",
            "Fighter" =>
                "Sustained trades · compare healing and repeated attacks with a bruiser build.",
            "Assassin" =>
                "Burst · look for dash triggers and resets. Check whether your damage is physical or magic.",
            _ => "Select a champion to explore compatible effects.",
        };

    public static string[] Keywords(string role) =>
        role switch
        {
            "Marksman" => ["attack speed", "on-hit", "critical", "attacks"],
            "Tank" => ["health", "armor", "resist"],
            "Mage" => ["ability power", "spell", "haste"],
            "Support" => ["shield", "heal", "ally"],
            "Assassin" => ["dash", "lethality", "penetration"],
            "Fighter" => ["damage", "heal", "attack"],
            _ => [],
        };
}

public record Entry(
    string Id,
    DateTime Time,
    string Mode,
    string Champion,
    string Result,
    int Queue,
    int Draft,
    int? Lp,
    int Minute
);

public sealed class Journal : IDisposable
{
    readonly SqliteConnection db;

    public Journal(string path)
    {
        db = new(
            new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()
        );
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText =
            "CREATE TABLE IF NOT EXISTS games (id TEXT PRIMARY KEY, payload TEXT NOT NULL)";
        cmd.ExecuteNonQuery();
    }

    public bool Add(Entry row)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT OR IGNORE INTO games VALUES ($id,$data)";
        cmd.Parameters.AddWithValue("$id", row.Id);
        cmd.Parameters.AddWithValue("$data", JsonSerializer.Serialize(row));
        return cmd.ExecuteNonQuery() == 1;
    }

    public List<Entry> Read()
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT payload FROM games ORDER BY rowid DESC";
        using var r = cmd.ExecuteReader();
        var items = new List<Entry>();
        while (r.Read())
            items.Add(JsonSerializer.Deserialize<Entry>(r.GetString(0))!);
        return items;
    }

    public void Dispose() => db.Dispose();
}

public sealed class Session(Journal journal)
{
    public readonly DateTime Start = DateTime.Now;
    public Frame Current = new();
    public DateTime? Queued;
    DateTime? draft;
    int queueSeconds,
        draftSeconds;
    string champion = "",
        mode = "",
        game = "";
    int? before;
    string queue = "";
    public List<Entry> Rows = journal.Read();
    public IEnumerable<Entry> Recent => Rows.Where(x => x.Time >= Start);
    public int Elapsed => Queued is { } t ? (int)(DateTime.Now - t).TotalSeconds : 0;

    public static string Score(IEnumerable<Entry> entries)
    {
        var games = entries.Where(x => x.Result is "Win" or "Loss").ToList();
        int w = games.Count(x => x.Result == "Win");
        return $"{w} W   {games.Count - w} L"
            + (games.Count > 0 ? $"    {100 * w / games.Count}%" : "");
    }

    public bool Record(string result, string champ, int? lp = null)
    {
        var entry = new Entry(
            game is "" or "0" ? Guid.NewGuid().ToString() : game,
            DateTime.Now,
            mode,
            champ,
            result,
            queueSeconds,
            draftSeconds,
            lp,
            (int)(DateTime.Now - Start).TotalMinutes
        );
        if (!journal.Add(entry))
            return false;
        Rows.Insert(0, entry);
        return true;
    }

    public IEnumerable<string> Apply(Frame next)
    {
        var prev = Current;
        Current = next;
        var notes = new List<string>();
        var now = DateTime.Now;
        if (prev.Phase != next.Phase)
        {
            if (prev.Phase == "Matchmaking" && Queued != null)
            {
                queueSeconds = Elapsed;
                Queued = null;
            }
            if (prev.Phase == "ChampSelect" && draft != null)
            {
                draftSeconds = (int)(now - draft.Value).TotalSeconds;
                draft = null;
                if (next.Phase == "Matchmaking")
                {
                    Record("Dodge", champion);
                    notes.Add("Back in queue after champion select");
                }
            }
            if (next.Phase == "Matchmaking")
            {
                Queued = now;
                game = champion = "";
                queueSeconds = draftSeconds = 0;
            }
            if (next.Phase == "ReadyCheck")
                notes.Add($"Match found · {queueSeconds}s in queue");
            if (next.Phase == "ChampSelect")
            {
                draft = now;
                notes.Add("Champion select · " + next.Role);
            }
            if (next.Phase is "Matchmaking" or "ChampSelect")
            {
                before = next.Points;
                queue = next.Queue;
            }
        }
        if (next.Mode != "")
            mode = next.Mode;
        if (next.Champion != "")
            champion = next.Champion;
        if (next.Game is not ("" or "0"))
            game = next.Game;
        if (
            next.Result != ""
            && game != ""
            && Record(next.Result, champion, queue == "420" ? next.Points - before : null)
        )
        {
            if (
                Recent.Where(x => x.Result != "Dodge").TakeWhile(x => x.Result == "Loss").Count()
                == 3
            )
                notes.Add("Three losses in a row · take a break?");
        }
        return notes;
    }
}
