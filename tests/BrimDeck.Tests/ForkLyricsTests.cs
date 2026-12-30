using BrimDeck.Core;
using System.IO.Compression;

internal static class ForkLyricsTests
{
    public static void Run(string root, Action<string, bool> check)
    {
        var track = new MediaTrack { Source = "Aeri", Title = "Demo", Artist = "Test", End = TimeSpan.FromSeconds(20) };
        const string snapshot = """{"id":"demo","title":"Demo","artist":"Test","duration":20}""";
        var dir = Directory.CreateDirectory(Path.Combine(root, "lyrics_cache"));
        using (var gzip = new GZipStream(File.Create(Path.Combine(dir.FullName, "demo-0.json.gz")), CompressionMode.Compress))
        using (var writer = new StreamWriter(gzip))
            writer.Write("""{"version":2,"video_id":"demo","set":{"sources":[{"sync":"None","lines":[]},{"sync":"Line","lines":[{"start":1000,"dur":2000,"text":"A"},{"start":4000,"dur":2000,"text":"B"}]}]}}""");
        var lyrics = AeriLyrics.Read(track, snapshot, root);
        check("Aeri cache matches active song and respects millisecond boundaries",
            lyrics != null && lyrics.At(1).Current == "A" && lyrics.At(3).Current == "♪" && lyrics.At(4).Current == "B"
            && lyrics.At(6).Current == "♪" && lyrics.At(1.5).Current == "A"
            && AeriLyrics.Read(track with { Title = "Next" }, snapshot, root) == null);
    }
}
