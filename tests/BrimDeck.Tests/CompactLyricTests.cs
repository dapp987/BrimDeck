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

        var gap = new CompactLyricGap();
        string? Video(string line, long ms, string media = "a", bool seeking = false) =>
            gap.Show(line, ms, browser: true, music: false, media, seeking);
        check("Compact lyrics show the title until a real cue",
            Video("", 0) is null && Video("   ", 20) is null && gap.Show("♪", 100) is null);
        check("Compact lyrics retain brief gaps and steady room without stale cues",
            Video("one", 200) == "one" && gap.Room(100, 14) == 100 &&
            Video("", 300) == "one" && Video("", 799) == "one" && Video("", 800) == "•••" &&
            gap.Room(15, 14) == 100 && Video("two", 900) == "two" && gap.Room(40, 14) == 100 &&
            Video("", 930, seeking: true) == "•••" && Video("", 940, "b") is null && gap.Room(50, 14) == 50);
        check("Compact lyrics clear when captions disappear or the song changes",
            Video("text", 950) == "text" && gap.Show("", 960) is null && gap.Show("♪", 970) is null);
        check("Compact music gaps follow elapsed time and reset on seeks",
            gap.Show("line", 1000) == "line" && gap.Show("♪", 1200) == "line" &&
            gap.Show("♪", 1700) == "♪" && gap.Show("new", 1800) == "new" &&
            gap.Show("♪", 1810, seeking: true) == "♪");
        gap.Reset();
        check("Compact lyric reset forgets both cue and width",
            gap.Show("♪", 2000) is null && gap.Room(22, 14) == 22);
    }
}
