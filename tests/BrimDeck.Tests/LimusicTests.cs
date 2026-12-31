using System.Runtime.InteropServices;
using BrimDeck.Core;

internal static class LimusicTests
{
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_open16([MarshalAs(UnmanagedType.LPWStr)] string path, out IntPtr db);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_exec(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, IntPtr callback, IntPtr arg, IntPtr error);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_close(IntPtr db);

    public static async Task Run(Action<string, bool> check)
    {
        if (!OperatingSystem.IsWindows()) return;
        var track = new MediaTrack { AppId = "com.limusic.desktop", State = MediaState.Playing,
            Title = "Demo", Artist = "A & B", End = TimeSpan.FromSeconds(72) };
        var root = Directory.CreateTempSubdirectory("BrimDeck.Limusic.");
        string file = Path.Combine(root.FullName, "limusic.sqlite");
        Task<Lyrics?> Find(bool secondary = true) => LimusicLyrics.ReadAsync(track, file, CancellationToken.None, secondary);
        IntPtr db = 0;
        try
        {
            if (sqlite3_open16(file, out db) != 0) throw new IOException("Cannot create test cache");
            void Write(string sql)
            {
                if (sqlite3_exec(db, sql, 0, 0, 0) != 0) throw new IOException("Cannot seed test cache");
            }
            Write("""
                PRAGMA journal_mode=WAL;
                CREATE TABLE listen_songs(video_id TEXT PRIMARY KEY, song_json TEXT NOT NULL);
                CREATE TABLE lyrics_cache(video_id TEXT PRIMARY KEY, lyrics TEXT, fetched_at INTEGER NOT NULL);
                INSERT INTO listen_songs VALUES('one','{"video_id":"one","title":"Demo","artists":"A & B","duration":"1:12"}');
                INSERT INTO lyrics_cache VALUES('one','{"synced":true,"instrumental":false,"offset_ms":0,"lines":[
                  {"time_ms":1000,"end_time_ms":3000,"text":"青","romanized":"ao","translation":"blue"},
                  {"time_ms":4000,"end_time_ms":6000,"text":"B"}
                ]}',0);
                """);
            var lyrics = await Find();
            check("limusic reads a unique open WAL cache with timed secondary lyrics",
                lyrics is { Synced: true, Source: "limusic" }
                && lyrics.At(1).Current == "青" && lyrics.Lines[0] is { Romanization: "ao", Translation: "blue" }
                && lyrics.At(3).Current == "♪" && lyrics.At(4).Current == "B"
                && lyrics.At(6).Current == "♪" && lyrics.At(1.5).Current == "青");
            check("limusic suppresses both secondary tracks when disabled",
                (await Find(false))?.Lines[0] is { Text: "青", Romanization: "", Translation: "" });
            Write("""
                UPDATE lyrics_cache SET lyrics='{"synced":true,"lines":[
                  {"time_ms":1000,"text":"A B","words":[{"text":"A ","start_ms":1000,"end_ms":1400},{"text":"B","start_ms":1500,"end_ms":2000}]},
                  {"time_ms":2500,"text":"  "},
                  {"time_ms":4000,"text":"C","words":[{"text":"wrong","start_ms":4000,"end_ms":5000}]}
                ]}';
                """);
            lyrics = await Find();
            check("limusic retains word timing only for aligned text and clears explicit blank cues",
                lyrics?.Lines[0].Words is [{ Time: 1, Count: 2, Duration: .4 }, { Time: 1.5, Count: 1, Duration: .5 }]
                && lyrics.At(2.5).Current == "♪" && lyrics.At(4).Current == "C" && lyrics.Lines[^1].Words is null);
            Write("""
                INSERT INTO listen_songs VALUES('two','{"video_id":"two","title":"Demo","artists":"A & B","duration":"1:12"}');
                """);
            check("limusic refuses ambiguous recordings even if only one is cached", await Find() is null);
        }
        finally
        {
            if (db != 0) sqlite3_close(db);
            root.Delete(true);
        }
    }
}
