using System.Text.Json;

namespace Recall;

public record Loadout(
    string Champion,
    string Runes = "",
    string Spells = "",
    string Skin = "",
    string Build = "",
    string Tier = "A",
    string Combos = "",
    string Variant = "Standard",
    int ChampionId = 0,
    long RuneId = 0,
    int D = 0,
    int F = 0,
    int SkinId = 0,
    int[]? Items = null,
    string[]? Augments = null,
    string Conditions = ""
);

public record Profile(
    string Name,
    string Account = "",
    string Queue = "",
    string Role = "",
    string Bans = "",
    bool Alerts = true
)
{
    public List<Loadout> Pool { get; init; } = [];

    public Dictionary<string, List<Loadout>> Positions { get; init; } = new();
    public Dictionary<string, string[]> RoleBans { get; init; } = new();

    public List<Loadout> For(string role, bool create = false)
    {
        if (role == "")
            return Pool;
        string k = role.ToUpperInvariant();
        if (!Positions.TryGetValue(k, out var list))
        {
            if (!create)
                return Pool;
            Positions[k] = list = [];
        }
        return list.Count == 0 && !create ? Pool : list;
    }

    // A slot points to the first saved setup for a champion. Other variants stay intact.
    public Dictionary<string, string[]> PrioritySlots { get; init; } = new();

    public string[] Choices(string role)
    {
        string key = role.ToUpperInvariant();
        if (PrioritySlots.TryGetValue(key, out var saved))
            return [.. saved];
        var list = key == "" ? Pool : Positions.GetValueOrDefault(key);
        return (list ?? []).Select(x => x.Champion).Distinct()
            .Concat(["", "", ""]).Take(3).ToArray();
    }

    public string[] BanSlots(string role) =>
        (RoleBans.GetValueOrDefault(role.ToUpperInvariant()) ?? [])
            .Concat(["", ""]).Take(2).ToArray();

    public void Assign(string role, int index, string name, bool ban = false)
    {
        var key = role.ToUpperInvariant();
        var slots = ban ? BanSlots(key) : Choices(key);
        int previous = Array.IndexOf(slots, name);
        if (name != "" && previous >= 0)
            slots[previous] = slots[index];
        slots[index] = name;
        if (ban)
            RoleBans[key] = slots;
        else
        {
            var list = For(key, true);
            if (name != "" && !list.Any(c => c.Champion == name))
                list.Add(new(name, ChampionId: Reference.Id(name)));
            PrioritySlots[key] = slots;
        }
    }

    public Profile Live(string role)
    {
        var names = Choices(role);
        var key = names.All(string.IsNullOrEmpty) ? "" : role;
        var list = For(key);
        var picks = Choices(key).Select(n => list.Find(c => c.Champion == n))
            .OfType<Loadout>().DistinctBy(c => c.Champion).ToList();
        var bans = BanSlots(role);
        if (bans.All(string.IsNullOrEmpty))
            bans = BanSlots("");
        return this with
        {
            Pool = picks,
            Bans = bans.Any(n => n != "") ? string.Join(" → ", bans.Where(n => n != "")) : Bans,
        };
    }

    public Profile Copy() => JsonSerializer.Deserialize<Profile>(JsonSerializer.Serialize(this))!;

    public bool Matches(Frame f) =>
        (Account == "" || Account.Equals(f.Account, StringComparison.OrdinalIgnoreCase))
        && (
            Queue == ""
            || Queue.Equals(f.Mode, StringComparison.OrdinalIgnoreCase)
            || Queue == f.Queue
        )
        && (Role == "" || Role.Equals(f.Role, StringComparison.OrdinalIgnoreCase));
}

public class Preferences
{
    public string Language { get; set; } = "auto";
    public int SchemaVersion { get; set; } = 2;
    public AcceptOptions Rules { get; set; } = new();
    public List<string> Accounts { get; set; } = [];
    public Dictionary<string, SoundRule> Sounds { get; set; } = new();
    public bool AutoDraft { get; set; } = true;
    public bool CloseToTray { get; set; } = true;
    public bool Minimized { get; set; }
    public bool ShowWithLeague { get; set; }
    public bool QuitWithLeague { get; set; }
    public bool Hotkeys { get; set; }
    public bool Pin { get; set; }
    public bool RefreshData { get; set; } = true;
    public bool NativeAlerts { get; set; }
    public int Monitor { get; set; }
    public double Zoom { get; set; } = 1;
    public double WindowWidth { get; set; } = 1100;
    public double WindowHeight { get; set; } = 800;
    public int? Left { get; set; }
    public int? Top { get; set; }
    public List<Profile> Profiles { get; set; } = [new("Default")];
    public string Active { get; set; } = "Default";
    public bool AutoAccept { get; set; }
    public bool MatchProfile { get; set; } = true;
    public bool Desktop { get; set; } = true;
    public bool Audio { get; set; } = true;
    public bool Streamer { get; set; }
    public bool Overlay { get; set; }
    public bool Remote { get; set; }
    public bool Light { get; set; }
    public string Sound { get; set; } = "";
    public string Accent { get; set; } = "#69E4CA";

    public Profile Select(Frame f) =>
        (
            MatchProfile
                ? Profiles
                    .Where(p => p.Matches(f))
                    .OrderByDescending(p =>
                        (p.Account != "" ? 4 : 0) + (p.Queue != "" ? 2 : 0) + (p.Role != "" ? 1 : 0)
                    )
                    .ThenByDescending(p => p.Name == Active)
                    .FirstOrDefault()
                : null
        ) ?? Profiles.First(p => p.Name == Active);

    public static readonly JsonSerializerOptions Format = new() { WriteIndented = true };

    public static Preferences Parse(string json)
    {
        var p = JsonSerializer.Deserialize<Preferences>(json) ?? throw new InvalidDataException();
        if (
            p.SchemaVersion is not (1 or 2)
            || p.Rules == null
            || p.Rules.Queues == null
            || p.Accounts == null
            || p.Sounds == null
            || p.Sounds.Values.Any(x => x == null || x.Path == null || x.Volume is < 0 or > 100)
            || p.Zoom is < 0.75 or > 1.5
            || p.Rules.Minutes is < 0 or > 1440
            || p.Rules.Party is not ("Any" or "Solo" or "Party")
            || p.Profiles is not { Count: > 0 }
            || p.Profiles.Any(x =>
                x == null
                || string.IsNullOrWhiteSpace(x.Name)
                || x.Role == null
                || x.Queue == null
                || x.Account == null
                || x.Positions == null
                || x.RoleBans == null
                || x.RoleBans.Values.Any(b => b == null || b.Any(n => n == null))
                || x.PrioritySlots == null
                || x.PrioritySlots.Values.Any(v => v == null || v.Length != 3 || v.Any(n => n == null))
                || x.Positions.Values.Append(x.Pool)
                    .Any(list =>
                        list == null
                        || list.Any(c =>
                            string.IsNullOrWhiteSpace(c?.Champion)
                            || string.IsNullOrWhiteSpace(c.Variant)
                            || c.Tier == null
                            || c.Augments?.Any(v => v == null) == true
                        )
                        || list.DistinctBy(c =>
                                (c.Champion.ToUpperInvariant(), c.Variant.ToUpperInvariant())
                            )
                            .Count() != list.Count
                    )
            )
            || p.Profiles.DistinctBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Count()
                != p.Profiles.Count
            || !p.Profiles.Any(x => x.Name == p.Active)
            || p.Sound == null
            || p.Accent == null
        )
            throw new InvalidDataException("Invalid profiles");
        p.SchemaVersion = 2;
        if (p.Rules.Once || p.Rules.Minutes > 0)
            p.AutoAccept = false;
        return p;
    }

    public static Preferences Legacy(string text)
    {
        var d = new Dictionary<string, string>();
        foreach (var pair in text.Split(','))
        {
            var kv = pair.Split(':', 2);
            if (kv.Length == 2 && kv[1] != "Unselected")
                d[kv[0]] = kv[1];
        }
        string Read(string k) => d.GetValueOrDefault(k, "");
        var p = new Preferences();
        string bans = string.Join(
            ", ",
            new[] { Read("banName"), Read("backupBanName") }.Where(x => x != "")
        );
        foreach (
            var (name, keys) in new (string, string[])[]
            {
                ("Primary", ["champ", "champBackup"]),
                ("Secondary", ["secondaryChamp", "secondaryBackupChamp"]),
                ("Arena", Enumerable.Range(1, 5).Select(i => "arenaCrowdFavourite" + i).ToArray()),
            }
        )
        {
            var profile = new Profile(name, Queue: name == "Arena" ? "1700" : "", Bans: bans);
            foreach (var k in keys)
            {
                var c = Read(k + "Name");
                if (c != "" && !profile.Pool.Any(x => x.Champion == c))
                    profile.Pool.Add(
                        new(
                            c,
                            Read(k + "RuneName"),
                            (Read("spell1Name") + " " + Read("spell2Name")).Trim()
                        )
                    );
            }
            if (profile.Pool.Count > 0)
                p.Profiles.Add(profile);
        }
        p.Active = p.Profiles.Skip(1).FirstOrDefault()?.Name ?? "Default";
        return p;
    }
}

public class Store(string dir)
{
    public string PathFor(string file) => Path.Combine(dir, file);

    public string Warning = "";

    public Preferences Open()
    {
        Directory.CreateDirectory(dir);
        var file = PathFor("settings.json");
        var old = Path.Combine(dir, "..", "Leauge Auto Accept Config.txt");
        if (!File.Exists(file))
            return File.Exists(old) ? Preferences.Legacy(File.ReadAllText(old)) : new();
        try
        {
            return Preferences.Parse(File.ReadAllText(file));
        }
        catch
        {
            File.Copy(file, file + "." + DateTime.UtcNow.Ticks + ".invalid");
            Warning = "Settings damaged. Saved a copy and disabled auto-accept.";
            try
            {
                var p = Preferences.Parse(File.ReadAllText(file + ".bak"));
                p.AutoAccept = false;
                return p;
            }
            catch
            {
                return new();
            }
        }
    }

    public void Save(Preferences p)
    {
        var file = PathFor("settings.json");
        string json = JsonSerializer.Serialize(p, Preferences.Format);
        Preferences.Parse(json);
        File.WriteAllText(file + ".tmp", json);
        if (File.Exists(file))
        {
            var backups = Directory.CreateDirectory(PathFor("backups"));
            string key = DateTime.UtcNow.ToString("yyyyMMdd-HHmm");
            var copy = Path.Combine(backups.FullName, key + ".json");
            if (!File.Exists(copy))
                File.Copy(file, copy);
            foreach (
                var older in backups.GetFiles("*.json").OrderByDescending(f => f.Name).Skip(15)
            )
                older.Delete();
        }
        if (File.Exists(file))
            File.Replace(file + ".tmp", file, file + ".bak");
        else
            File.Move(file + ".tmp", file);
    }
}
