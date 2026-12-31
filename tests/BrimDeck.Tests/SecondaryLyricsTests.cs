using BrimDeck.Core;
internal static class SecondaryLyricsTests
{
    public static void Run(Action<string,bool> check)
    {
        var settings = new DeckSettings();
        var lyrics = new Lyrics([new LyricLine(1, "A", null, "T"){ Romanization = "R" },
            new LyricLine(3, "", null, "old"){ Romanization = "old" },
            new LyricLine(4, "A", null, "U"){Romanization="S"}],true,"demo");
        SecondaryLines At(double time) => lyrics.Around(time,0,0).Secondary(settings);
        check("Secondary lyrics are opt-in and follow the exact line across gaps and seeks",
            At(1).Count == 0 && !settings.MusicSecondaryLyrics);
        settings.MusicSecondaryLyrics = true;
        check("Secondary lyrics order romanization before translation without stale or duplicate rows",
            At(0).Count == 0 && At(1).Text == "R\nT" && At(3).Count == 0 && At(4).Text == "S\nU" && At(2).Text == "R\nT"
            && new LyricWindow([], "A", [], " a "){Romanization="A"}.Secondary(settings).Count == 0
            && new LyricWindow([], "A", [], " t "){Romanization="T"}.Secondary(settings).Text == "T");
        settings.MusicRomanization = false;
        check("Secondary lyric filters and bounded height preserve the main line",
            At(1).Text == "T" && At(1).Count == 1 && At(1).Depth(1) == 16 && At(3).Depth(1) == 0);
        settings.MusicSecondaryTranslation = false;
        check("Hidden secondary rows occupy no space", At(1).Count == 0);
    }
}
