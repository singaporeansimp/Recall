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

    public static Dictionary<string, string[]> Heroes = Load<Dictionary<string, string[]>>(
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
            return L.T("Waiting for team picks");
        var groups = tags.SelectMany(x => x)
            .GroupBy(x => x)
            .Select(g => $"{g.Count()} {L.T(g.Key)}");
        int magic = tags.Count(x => x.FirstOrDefault() == "Mage"),
            physical = tags.Count(x => x.FirstOrDefault() == "Marksman");
        return string.Join("  ·  ", groups)
            + $"\n{L.T("Role proxy only")}    {physical} {L.T("physical")}  /  {magic} {L.T("magic")}  /  {tags.Length - magic - physical} {L.T("unclassified")}";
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
    int Minute,
    string Account = "",
    string Role = "",
    string QueueId = "",
    GameDetails? Stats = null,
    string[]? Bans = null,
    string[]? Available = null,
    string[]? Priority = null,
    string Assignment = ""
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
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS games (id TEXT PRIMARY KEY,payload TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS matches(account TEXT NOT NULL,id TEXT NOT NULL,finished TEXT NOT NULL,mode TEXT,champion TEXT,result TEXT,queueSeconds INTEGER,draftSeconds INTEGER,lp INTEGER,minute INTEGER,role TEXT,queueId TEXT,details TEXT,bans TEXT,available TEXT,priority TEXT,assignment TEXT,PRIMARY KEY(account,id));
            CREATE TABLE IF NOT EXISTS choices(account TEXT,id TEXT,kind TEXT,position INTEGER,value TEXT,PRIMARY KEY(account,id,kind,position));
            CREATE INDEX IF NOT EXISTS timeline ON matches(account,finished);
            """;
        cmd.ExecuteNonQuery();
        cmd.CommandText = "PRAGMA user_version";
        if (Convert.ToInt32(cmd.ExecuteScalar()) == 0)
        {
            var old = new List<Entry>();
            cmd.CommandText = "SELECT payload FROM games";
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                    old.Add(JsonSerializer.Deserialize<Entry>(r.GetString(0))!);
            foreach (var entry in old)
                Add(entry);
            cmd.CommandText = "PRAGMA user_version=2";
            cmd.ExecuteNonQuery();
        }
    }

    public bool Add(Entry row, bool replace = false)
    {
        using var transaction = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText =
            (replace ? "INSERT OR REPLACE" : "INSERT OR IGNORE")
            + " INTO matches VALUES ($a,$i,$t,$m,$c,$r,$q,$d,$l,$z,$o,$k,$s,$b,$v,$p,$f)";
        var values = new object?[]
        {
            row.Account,
            row.Id,
            row.Time.ToString("O"),
            row.Mode,
            row.Champion,
            row.Result,
            row.Queue,
            row.Draft,
            row.Lp,
            row.Minute,
            row.Role,
            row.QueueId,
            JsonSerializer.Serialize(row.Stats),
            JsonSerializer.Serialize(row.Bans),
            JsonSerializer.Serialize(row.Available),
            JsonSerializer.Serialize(row.Priority),
            row.Assignment,
        };
        for (int i = 0; i < values.Length; i++)
            cmd.Parameters.AddWithValue("$" + "aitmcrqdlzoksbvpf"[i], values[i] ?? DBNull.Value);
        if (cmd.ExecuteNonQuery() == 0)
            return false;
        cmd.Parameters.Clear();
        cmd.Parameters.AddWithValue("$a", row.Account);
        cmd.Parameters.AddWithValue("$i", row.Id);
        cmd.CommandText = "DELETE FROM choices WHERE account=$a AND id=$i";
        cmd.ExecuteNonQuery();
        void Write(string key, IEnumerable<string> list)
        {
            int index = 0;
            foreach (var item in list)
            {
                using var choice = db.CreateCommand();
                choice.Transaction = transaction;
                choice.CommandText = "INSERT INTO choices VALUES ($a,$i,$k,$n,$v)";
                choice.Parameters.AddWithValue("$a", row.Account);
                choice.Parameters.AddWithValue("$i", row.Id);
                choice.Parameters.AddWithValue("$k", key);
                choice.Parameters.AddWithValue("$n", index++);
                choice.Parameters.AddWithValue("$v", item);
                choice.ExecuteNonQuery();
            }
        }
        Write("augment", row.Stats?.Augments ?? []);
        Write("item", (row.Stats?.Items ?? []).Select(x => x.ToString()));
        Write("ban", row.Bans ?? []);
        transaction.Commit();
        return true;
    }

    public List<Entry> Read()
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT * FROM matches ORDER BY finished DESC,rowid DESC";
        using var r = cmd.ExecuteReader();
        var result = new List<Entry>();
        while (r.Read())
        {
            string[]? List(int i) => JsonSerializer.Deserialize<string[]>(r.GetString(i));
            result.Add(
                new(
                    r.GetString(1),
                    DateTime.Parse(
                        r.GetString(2),
                        null,
                        System.Globalization.DateTimeStyles.RoundtripKind
                    ),
                    r.GetString(3),
                    r.GetString(4),
                    r.GetString(5),
                    r.GetInt32(6),
                    r.GetInt32(7),
                    r.IsDBNull(8) ? null : r.GetInt32(8),
                    r.GetInt32(9),
                    r.GetString(0),
                    r.GetString(10),
                    r.GetString(11),
                    JsonSerializer.Deserialize<GameDetails>(r.GetString(12)),
                    List(13),
                    List(14),
                    List(15),
                    r.GetString(16)
                )
            );
        }
        return result;
    }

    public void Dispose() => db.Dispose();
}

public sealed class Session(Journal journal, Preferences? settings = null)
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
    public IEnumerable<Entry> Recent =>
        Rows.Where(x => x.Time >= Start && x.Account == Current.Account);

    public void Edit(Entry row)
    {
        journal.Add(row, true);
        Rows = journal.Read();
    }

    public void Sync(IEnumerable<Entry> history)
    {
        foreach (var x in history.Where(x => x.Account == Current.Account && x.Account != ""))
        {
            var old = Rows.FirstOrDefault(t => t.Account == x.Account && t.Id == x.Id);
            if (old == null)
                journal.Add(x);
            else if (old.Stats == null || old.Stats.Seconds == 0)
                journal.Add(
                    old with
                    {
                        Result = x.Result,
                        Champion = x.Champion,
                        Stats = (x.Stats ?? new GameDetails()) with
                        {
                            Notes = old.Stats?.Notes ?? "",
                            Duo = old.Stats?.Duo ?? "",
                            Augments = old.Stats?.Augments,
                        },
                    },
                    true
                );
        }
        Rows = journal.Read();
    }

    Frame? selected;
    string[]? pool;
    string[]? options;
    string oldRank = "";

    static string Division(string rank) => rank.Split('·')[0].Trim();

    public static int? Delta(string oldRank, int? before, string newRank, int? after)
    {
        if (before == null || after == null)
            return null;
        if (oldRank == newRank && oldRank != "")
            return after - before;
        var ladder = (
            from t in new[] { "IRON", "BRONZE", "SILVER", "GOLD", "PLATINUM", "EMERALD", "DIAMOND" }
            from d in new[] { "IV", "III", "II", "I" }
            select t + " " + d
        ).ToList();
        int a = ladder.IndexOf(oldRank),
            b = ladder.IndexOf(newRank);
        return a < 0 || b < 0 || Math.Abs(b - a) > 1 ? null : 100 * (b - a) + after - before;
    }

    public int Elapsed => Queued is { } t ? (int)(DateTime.Now - t).TotalSeconds : 0;

    public static string Score(IEnumerable<Entry> entries)
    {
        var games = entries.Where(x => x.Result is "Win" or "Loss").ToList();
        int w = games.Count(x => x.Result == "Win");
        return $"{w} {L.T("W")}   {games.Count - w} {L.T("L")}"
            + (games.Count > 0 ? $"    {100 * w / games.Count}%" : "");
    }

    public bool Record(string result, string champ, int? lp = null)
    {
        var stats = Current.Stats;
        if (selected?.Draft is { } draftData)
        {
            stats = (stats ?? new GameDetails()) with
            {
                Spells =
                    Reference.Current.Spell(draftData.D)
                    + " / "
                    + Reference.Current.Spell(draftData.F),
                Runes = selected.Gear?.Pages.GetValueOrDefault(selected.Gear.Current, "") ?? "",
            };
        }
        var entry = new Entry(
            game is "" or "0" ? Guid.NewGuid().ToString() : game,
            DateTime.Now,
            mode,
            champ,
            result,
            queueSeconds,
            draftSeconds,
            lp,
            (int)(DateTime.Now - Start).TotalMinutes,
            Current.Account,
            selected?.Role ?? "",
            queue,
            stats,
            selected?.Draft?.Banned,
            options,
            pool,
            selected?.Assignment ?? ""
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
        if (prev.Account != "" && next.Account != "" && next.Account != prev.Account)
        {
            selected = null;
            pool = options = null;
            game = champion = mode = queue = "";
            before = null;
            Queued = draft = null;
        }
        if (next.Draft != null)
        {
            selected = next;
            if (next.Draft.Pickable.Length > 0 && next.Champion == "")
            {
                options = next.Draft.Pickable;
                pool = settings
                    ?.Select(next)
                    .Live(next.Role)
                    .Pool.Select(x => x.Champion)
                    .ToArray();
            }
        }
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
                selected = null;
                pool = options = null;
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
                oldRank = Division(next.Rank);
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
            && Record(
                next.Result,
                champion,
                queue == "420" ? Delta(oldRank, before, Division(next.Rank), next.Points) : null
            )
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
