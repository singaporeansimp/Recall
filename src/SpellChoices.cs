namespace Recall;

public static class SpellChoices
{
    // Standard spells first, then Clarity, Mark and Flee. The full catalogue also
    // contains placeholders, retired spells and alternate IDs for special modes.
    static readonly int[] ids = [4, 14, 12, 11, 6, 7, 21, 3, 1, 13, 32, 2201];

    public static int Canonical(int id) => id switch
    {
        71 => 1,
        73 => 3,
        74 or 2202 => 4,
        76 => 6,
        77 => 7,
        711 => 11,
        712 => 12,
        713 => 13,
        714 => 14,
        721 => 21,
        39 => 32,
        _ => id,
    };

    public static IEnumerable<int> Options(Reference data) =>
        ids.Where(data.Spells.ContainsKey).DistinctBy(L.Spell, StringComparer.CurrentCultureIgnoreCase);

    public static bool Allowed(int value, int other) =>
        value == 0 || Canonical(value) != Canonical(other);
}
