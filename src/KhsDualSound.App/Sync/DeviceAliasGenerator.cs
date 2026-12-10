namespace KhsDualSound.App.Sync;

public static class DeviceAliasGenerator
{
    private static readonly string[] Nouns =
    [
        "موج",
        "آوا",
        "طنین",
        "ریتم",
        "نسیم",
        "پژواک",
        "نغمه",
        "بیت",
        "صدا",
        "ملودی"
    ];

    private static readonly string[] Adjectives =
    [
        "لیمویی",
        "آبی",
        "روشن",
        "نقره‌ای",
        "طلایی",
        "سبز",
        "آرام",
        "خورشید",
        "ابری",
        "تازه"
    ];

    public static string Generate(string? seed = null)
    {
        int hash = !string.IsNullOrWhiteSpace(seed)
            ? Math.Abs(StringComparer.Ordinal.GetHashCode(seed))
            : Random.Shared.Next(0, int.MaxValue);

        string noun = Nouns[hash % Nouns.Length];
        string adj = Adjectives[(hash / Nouns.Length) % Adjectives.Length];
        return $"{noun} {adj}";
    }
}
