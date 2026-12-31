using BrimDeck.Core;

internal static class CompactLyricTests
{
    public static void Run(Action<string, bool> check)
    {
        check("Static compact music skips periodic ticks but keeps lyrics, bars and player clocks",
            !CompactMusicLayout.NeedsMusicTick(CompactMusicText.None, false, false)
            && !CompactMusicLayout.NeedsMusicTick(CompactMusicText.Title, false, false)
            && CompactMusicLayout.NeedsMusicTick(CompactMusicText.Lyrics, false, false)
            && CompactMusicLayout.NeedsMusicTick(CompactMusicText.None, true, false)
            && CompactMusicLayout.NeedsMusicTick(CompactMusicText.Title, false, true));

        check("Compact cover and monitors stay on the primary row at all lyric depths",
            new[]{ 0d, 16, 32 }.All(extra =>
            {
                var icon = SecondaryLines.PrimaryBox(18, extra, false);
                var title = SecondaryLines.PrimaryBox(18 + extra, extra, true);
                var auto = SecondaryLines.PrimaryBox(double.NaN, extra, false);
                return icon.Height == 18 && title.Height == 18 && auto.Bottom == extra;
            }));
        var gap = new CompactLyricGap();
        string? Video(string line, long ms, string media = "a", bool seeking = false) =>
            gap.Show(line, ms, browser: true, music: false, media, seeking);
        check("Compact lyrics show the title until a real cue",
            Video("", 0) is null && Video("   ", 20) is null && gap.Show("♪", 100) is null);
        check("Compact lyrics retain brief gaps and gap width without stale cues",
            Video("one", 200) == "one" && gap.Room(100, 14) == 100 &&
            Video("", 300) == "one" && Video("", 799) == "one" && Video("", 800) == "•••" &&
            gap.Room(15, 14) == 100 && Video("two", 900) == "two" && gap.Room(40, 14) == 40 &&
            Video("", 930, seeking: true) == "•••" && Video("", 940, "b") is null && gap.Room(50, 14) == 50);
        check("Compact lyrics clear when captions disappear or the song changes",
            Video("text", 950) == "text" && gap.Show("", 960) is null && gap.Show("♪", 970) is null);
        check("Compact music gaps follow elapsed time and reset on seeks",
            gap.Show("line", 1000) == "line" && gap.Show("♪", 1200) == "line" &&
            gap.Show("♪", 1700) == "♪" && gap.Show("new", 1800) == "new" &&
            gap.Show("♪", 1810, seeking: true) == "♪");
        var timed = new CompactLyricGap();
        var both = new SecondaryLines("reading", "translation");
        check("Compact secondary lines survive the final word and expire with the primary",
            timed.Show("A", 0, secondary: both) == "A" && timed.Secondary == both
            && timed.Show("♪", 100) == "A" && timed.Secondary == both
            && timed.Show("♪", 599) == "A" && timed.Secondary == both
            && timed.Show("♪", 600) == "♪" && timed.Secondary.Count == 0);
        check("Compact secondary lines reset on repeated text, seek and media switch",
            timed.Show("A", 700, secondary: both) == "A" && timed.Show("A", 800) == "A" && timed.Secondary.Count == 0
            && timed.Show("B", 900, secondary: both) == "B" && timed.Show("♪", 901, seeking: true) == "♪"
            && timed.Secondary.Count == 0 && timed.Show("C", 950, true, false, "x", secondary: both) == "C"
            && timed.Show("", 960, true, false, "x") == "C" && timed.Secondary == both
            && timed.Show("", 970, true, false, "y") == null && timed.Secondary.Count == 0);
        check("Browser and music widths shrink on a shorter cue but not during gaps",
            Video("long", 1900) == "long" && gap.Room(300, 14) == 300 &&
            Video("", 2000) == "long" && Video("", 2500) == "•••" && gap.Room(20, 14) == 300 &&
            Video("short", 2600) == "short" && gap.Room(60, 14) == 60 &&
            gap.Show("song", 2700) == "song" && gap.Room(200, 14) == 200 &&
            gap.Show("short", 2800) == "short" && gap.Room(45, 14) == 45);
        gap.Reset();
        check("Compact lyric reset forgets both cue and width",
            gap.Show("♪", 2000) is null && gap.Room(22, 14) == 22);
    }
}
