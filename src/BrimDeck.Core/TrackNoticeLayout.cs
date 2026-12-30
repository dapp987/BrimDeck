namespace BrimDeck.Core;

// Track showcases use the longer measured line. The normal compact island is only the
// anchor, never a limit on the words. Keep the same centre unless an edge would clip.
public static class TrackNoticeLayout
{
    public static string Artist(string title, string artist)
    {
        string value = artist.Trim();
        return value.Equals(title.Trim(), StringComparison.OrdinalIgnoreCase)
            || value.Equals("Unknown Artist", StringComparison.OrdinalIgnoreCase)
            || value.Equals("Unknown", StringComparison.OrdinalIgnoreCase) ? "" : value;
    }

    public static double Cover(double scale, bool twoRows) => Math.Round((twoRows ? 34 : 24) * scale);
    public static double Gap(double scale) => Math.Round(9 * scale);

    public static DipRect Fit(DipRect row, DipRect work, double scale, double inset, double textWidth, double textHeight, bool twoRows)
    {
        double cover = Cover(scale, twoRows);
        double desired = 2 * inset + cover + Gap(scale) + Math.Ceiling(textWidth) + 2 * scale;
        double width = Math.Min(Math.Max(1, work.Width), Math.Clamp(Math.Ceiling(desired), 140 * scale, 560 * scale));
        double height = Math.Min(Math.Max(1, work.Height), Math.Max(row.Height, Math.Ceiling(Math.Max(cover, textHeight) + 12 * scale)));
        double x = Math.Clamp(row.X + (row.Width - width) / 2, work.X, Math.Max(work.X, work.Right - width));
        // An island intentionally docked over a taskbar keeps that edge.
        return new(x, Math.Max(0, Math.Min(row.Y, work.Bottom - height)), width, height);
    }
}
