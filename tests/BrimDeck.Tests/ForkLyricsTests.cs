using System.Net;
using System.Runtime.InteropServices;
using BrimDeck.Core;
using System.IO.Compression;

internal static class ForkLyricsTests
{
    public static async Task Run(string root, Action<string, bool> check)
    {
        CompactLyricTests.Run(check);
        var track = new MediaTrack { Source = "Aeri", Title = "Demo", Artist = "Test", End = TimeSpan.FromSeconds(20) };

        var dir = Directory.CreateDirectory(Path.Combine(root, "lyrics_cache"));
        using (var gzip = new GZipStream(File.Create(Path.Combine(dir.FullName, "demo-0.json.gz")), CompressionMode.Compress))
        using (var writer = new StreamWriter(gzip))
            writer.Write("""{"version":2,"video_id":"demo","set":{"sources":[{"sync":"None","lines":[]},{"sync":"Line","lines":[{"start":1000,"dur":2000,"text":"A"},{"start":4000,"dur":2000,"text":"B"}]}]}}""");
        var lyrics = AeriLyrics.ReadCache(root, "demo");
        check("Aeri cache respects millisecond boundaries",
            lyrics != null && lyrics.At(1).Current == "A" && lyrics.At(3).Current == "♪" && lyrics.At(4).Current == "B"
            && lyrics.At(6).Current == "♪" && lyrics.At(1.5).Current == "A");
        var paused = track with { State = MediaState.Paused, ReportedPosition = TimeSpan.FromSeconds(1) };
        var later = paused.PositionAt.AddSeconds(1.5);
        check("Aeri follows pause, double speed and seek on the media timeline",
            lyrics!.At(paused, later).Current == "A" &&
            lyrics.At(paused with { State = MediaState.Playing, Rate = 2 }, later).Current == "B" &&
            lyrics.At(paused, later).Current == "A");
        check("Aeri only accepts its Windows session",
            AeriLyrics.IsAeri(track with { Source = "", AppId = @"C:\Apps\ytm-rs.exe" }) &&
            !AeriLyrics.IsAeri(track with { Source = "NotAeri" }));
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
        var selected = AeriLyrics.ReadCache(root, "demo");
        check("Aeri custom lyrics take priority and keep aligned word timing",
            selected?.At(1).Current == "C D" && selected.Lines[0].Words is [{ Count: 2 }, { Time: 1.5, Duration: 1.5 }]);
        Save(words.Replace("demo", "wrong"));
        check("Aeri skips mismatched custom cache IDs", AeriLyrics.ReadCache(root, "demo")?.At(1).Current == "A");
        File.WriteAllText(path, "broken");
        check("Aeri skips broken custom gzip", AeriLyrics.ReadCache(root, "demo")?.At(1).Current == "A");
        File.Delete(Path.Combine(dir.FullName, "demo-0.json.gz"));
        Save(words.Replace("Word", "None"));
        check("Untimed Aeri data leaves the usual providers available", AeriLyrics.ReadCache(root, "demo") == null);
        if (OperatingSystem.IsWindows()) await History(root, check);
    }

    private sealed class Fallback : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var json = request.RequestUri?.Host == "lrclib.net"
                ? """{"trackName":"Demo","artistName":"Test","duration":20,"syncedLyrics":"[00:01.00]Fallback"}"""
                : "{}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }

    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_open16([MarshalAs(UnmanagedType.LPWStr)] string path, out IntPtr db);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_exec(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, IntPtr callback, IntPtr arg, IntPtr error);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_close(IntPtr db);

    private static async Task History(string root, Action<string, bool> check)
    {
        using var http = new HttpClient(new Fallback());
        using var service = new LyricsService(http) { AeriDataDirectory = root };
        var track = new MediaTrack
        {
            AppId = @"C:\Apps\ytm-rs.exe", Source = "ytm-rs", Title = "Demo", Artist = "Test",
            State = MediaState.Playing, End = TimeSpan.FromSeconds(20)
        };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        async Task<string> Line(MediaTrack session) => (await service.FindAsync(session, true, timeout.Token)).At(1).Current;
        var file = Path.Combine(root, "history.db");
        check("Missing Aeri history falls back without creating a database", await Line(track) == "Fallback" && !File.Exists(file));
        if (sqlite3_open16(file, out var db) != 0) throw new IOException("Cannot open test history");
        try
        {
            void Write(string sql)
            {
                if (sqlite3_exec(db, sql, 0, 0, 0) != 0) throw new IOException("Cannot seed test history");
            }
            Write("""
                PRAGMA journal_mode=WAL;
                CREATE TABLE songs(id TEXT PRIMARY KEY, title TEXT NOT NULL, length_ms INTEGER);
                CREATE TABLE song_artists(song_id TEXT NOT NULL, pos INTEGER NOT NULL, name TEXT NOT NULL, PRIMARY KEY(song_id,pos));
                INSERT INTO songs VALUES('late','Demo',20000),('other','Demo',30000);
                INSERT INTO song_artists VALUES('late',0,'Test'),('other',0,'Test');
                """);
            check("Aeri history without cached lyrics falls back", await Line(track) == "Fallback");
            using (var gzip = new GZipStream(File.Create(Path.Combine(root, "lyrics_cache", "late-1.json.gz")), CompressionMode.Compress))
            using (var writer = new StreamWriter(gzip))
                writer.Write("""{"version":2,"video_id":"late","set":{"sources":[{"sync":"Line","lines":[{"start":1000,"dur":2000,"text":"A"}]}]}}""");
            check("An open WAL history resolves a later cache on retry", await Line(track) == "A");
            check("A different track, artist or duration cannot reuse the previous lyrics",
                await Line(track with { Title = "Next" }) != "A" && await Line(track with { Artist = "Other" }) != "A"
                && await Line(track with { End = TimeSpan.Zero }) != "A");
            check("Stopped and unrelated sessions bypass Aeri", await Line(track with { State = MediaState.Stopped }) == "Fallback"
                && await Line(track with { Source = "Other", AppId = "player.exe" }) == "Fallback");
            Write("UPDATE songs SET length_ms = 20000 WHERE id='other'");
            check("Ambiguous versions fall back even if only one has a cache", await Line(track) == "Fallback");
            Write("INSERT INTO song_artists VALUES('late',1,'Étoile'); UPDATE songs SET title='O''Brien' WHERE id='late'");
            check("Aeri matches ordered artist names and literal punctuation",
                await Line(track with { Title = "O'Brien", Artist = "Test, Étoile" }) == "A"
                && await Line(track with { Title = "O'Brien", Artist = "Étoile, Test" }) != "A");
            bool cancelled = false;
            try { await service.FindAsync(track, true, new CancellationToken(true)); }
            catch (OperationCanceledException) { cancelled = true; }
            check("Cancelled Aeri requests do not return stale data", cancelled);
        }
        finally { sqlite3_close(db); }
    }
}
