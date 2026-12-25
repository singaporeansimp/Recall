namespace Recall;

public record SoundRule(string Path = "", int Volume = 80, bool Enabled = true);

public record AcceptOptions(
    string[] Queues,
    string Party = "Any",
    bool Once = false,
    int Minutes = 0,
    bool PauseDodge = false,
    bool PauseFailure = true
)
{
    public AcceptOptions()
        : this([]) { }

    public string Block(string queue, int? party, DateTimeOffset start, DateTimeOffset now)
    {
        if (Minutes > 0 && now >= start.AddMinutes(Minutes))
            return "Timer expired";
        if (Queues.Length > 0 && !Queues.Contains(queue))
            return queue == "" ? "Waiting for queue" : "Queue excluded";
        if (Party != "Any" && party is not > 0)
            return "Party size unknown";
        if (Party == "Solo" && party != 1 || Party == "Party" && party < 2)
            return "Party filter";
        return "";
    }
}

public static class Modes
{
    public static readonly Dictionary<string, string> Names = new()
    {
        [""] = "Any queue",
        ["420"] = "Ranked Solo/Duo",
        ["440"] = "Ranked Flex",
        ["400"] = "Normal Draft",
        ["480"] = "Swiftplay",
        ["450"] = "ARAM",
        ["2400"] = "ARAM Mayhem",
        ["1700"] = "Arena",
        ["490"] = "Quickplay",
        ["1710"] = "Arena 1710",
        ["2401"] = "Mayhem 2401",
        ["2403"] = "Mayhem 2403",
        ["2405"] = "Mayhem 2405",
        ["2450"] = "Mayhem Classic-ish",
        ["2410"] = "Mayhem Tournament",
        ["3240"] = "Mayhem 3240",
        ["3270"] = "Mayhem 3270",
        ["3280"] = "Mayhem Classic-ish 3280",
        ["CLASSIC"] = "All Classic",
        ["ARAM"] = "All ARAM",
    };
    public static readonly Dictionary<string, string> Roles = new()
    {
        [""] = "Fallback",
        ["TOP"] = "Top",
        ["JUNGLE"] = "Jungle",
        ["MIDDLE"] = "Mid",
        ["BOTTOM"] = "ADC",
        ["UTILITY"] = "Support",
    };

    public static string Label(string id) => Names.GetValueOrDefault(id, id);
}
