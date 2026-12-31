namespace BrimDeck.Core;

public readonly record struct SecondaryLines(string First, string Second)
{
    public int Count => string.IsNullOrEmpty(First) ? 0 : string.IsNullOrEmpty(Second) ? 1 : 2;
    public string Text => Count switch { 2 => First + "\n" + Second, 1 => First, _ => "" };
    public double Depth(double scale) => Count * Math.Ceiling(16 * scale);
}

public static class SecondaryLyricSelection
{
    public static SecondaryLines Secondary(this LyricWindow line, DeckSettings settings)
    {
        if (!settings.MusicSecondaryLyrics || string.IsNullOrWhiteSpace(line.Current) || line.Current is "♪" or "•••") return default;
        static string Clean(string? value) => (value ?? "").Trim().Replace('\n', ' ').Replace('\r', ' ');
        static bool Same(string x, string y) => string.Equals(x, y, StringComparison.OrdinalIgnoreCase);
        string primary = line.Current.Trim();
        string roman = settings.MusicRomanization ? Clean(line.Romanization) : "";
        string translation = settings.MusicSecondaryTranslation ? Clean(line.Translation) : "";
        if (Same(roman, primary)) roman = "";
        if (Same(translation, primary) || Same(translation, roman)) translation = "";
        return roman.Length > 0 ? new(roman, translation) : translation.Length > 0 ? new(translation, "") : default;
    }
}
