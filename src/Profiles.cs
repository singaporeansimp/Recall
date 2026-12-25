using System.Text.Json;

namespace Recall;

public record Loadout(
    string Champion,
    string Runes = "",
    string Spells = "",
    string Skin = "",
    string Build = "",
    string Tier = "A",
    string Combos = ""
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
    public int SchemaVersion { get; init; } = 1;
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
            p.SchemaVersion != 1
            || p.Profiles is not { Count: > 0 }
            || p.Profiles.Any(x =>
                x == null
                || string.IsNullOrWhiteSpace(x.Name)
                || x.Role == null
                || x.Queue == null
                || x.Account == null
                || x.Pool == null
                || x.Pool.Any(c => string.IsNullOrWhiteSpace(c?.Champion))
                || x.Pool.DistinctBy(c => c.Champion, StringComparer.OrdinalIgnoreCase).Count()
                    != x.Pool.Count
            )
            || p.Profiles.DistinctBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Count()
                != p.Profiles.Count
            || !p.Profiles.Any(x => x.Name == p.Active)
            || p.Sound == null
            || p.Accent == null
        )
            throw new InvalidDataException("Invalid profiles");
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
            File.Replace(file + ".tmp", file, file + ".bak");
        else
            File.Move(file + ".tmp", file);
    }
}
