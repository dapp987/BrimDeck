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
        var paused = track with { State = MediaState.Paused, ReportedPosition = TimeSpan.FromSeconds(1) };
        var later = paused.PositionAt.AddSeconds(1.5);
        check("Aeri follows pause, double speed and seek on the media timeline",
            lyrics!.At(paused, later).Current == "A" &&
            lyrics.At(paused with { State = MediaState.Playing, Rate = 2 }, later).Current == "B" &&
            lyrics.At(paused, later).Current == "A");
        check("Aeri only accepts its Windows session and matching metadata",
            AeriLyrics.IsAeri(track with { Source = "", AppId = @"C:\Apps\ytm-rs.exe" }) &&
            !AeriLyrics.IsAeri(track with { Source = "NotAeri" }) &&
            AeriLyrics.Read(track with { Artist = "Other" }, snapshot, root) == null &&
            AeriLyrics.Read(track with { End = TimeSpan.FromSeconds(50) }, snapshot, root) == null &&
            AeriLyrics.Read(track, "{", root) == null);
        var custom = Directory.CreateDirectory(Path.Combine(root, "lyrics_custom"));
        string path = Path.Combine(custom.FullName, "demo.json.gz");
        void Save(string json)
        {
            using var gzip = new GZipStream(File.Create(path), CompressionMode.Compress);
            using var writer = new StreamWriter(gzip);
            writer.Write(json);
        }
        const string words = """{"version":1,"video_id":"demo","set":{"sources":[{"sync":"Word","lines":[{"start":1000,"dur":2000,"text":"C D","parts":[{"start":1000,"dur":500,"text":"C ","bg":false},{"start":1500,"dur":1500,"text":"D","bg":false}]}]}]}}""";
        Save(words);
        var selected = AeriLyrics.Read(track, snapshot, root);
        check("Aeri custom lyrics take priority and keep aligned word timing",
            selected?.At(1).Current == "C D" && selected.Lines[0].Words is [{ Count: 2 }, { Time: 1.5, Duration: 1.5 }]);
        Save(words.Replace("demo", "wrong"));
        check("Aeri skips mismatched custom cache IDs", AeriLyrics.Read(track, snapshot, root)?.At(1).Current == "A");
        File.WriteAllText(path, "broken");
        check("Aeri skips broken custom gzip", AeriLyrics.Read(track, snapshot, root)?.At(1).Current == "A");
        File.Delete(Path.Combine(dir.FullName, "demo-0.json.gz"));
        Save(words.Replace("Word", "None"));
        check("Untimed Aeri data leaves the usual providers available", AeriLyrics.Read(track, snapshot, root) == null);
    }
}
