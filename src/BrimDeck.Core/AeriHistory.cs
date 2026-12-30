using System.Runtime.InteropServices;

namespace BrimDeck.Core;

// Aeri 0.5.1 stores artists in display order and joins their names with ", ".
// The current track comes from SMTC. Never guess from the most recent play.
internal static class AeriHistory
{
    private const string Query = """
        SELECT s.id FROM songs AS s
        WHERE s.title = ?1 AND s.length_ms > 0 AND abs(s.length_ms - ?2) <= 2000
          AND (SELECT group_concat(name, ', ') FROM
               (SELECT name FROM song_artists WHERE song_id = s.id ORDER BY pos)) = ?3
        LIMIT 2
        """;

    internal static string? Match(string file, MediaTrack track, CancellationToken token)
    {
        if (!File.Exists(file)) return null;
        const int readOnly = 1, row = 100, done = 101;
        IntPtr db = 0, statement = 0;
        try
        {
            if (sqlite3_open_v2(file, out db, readOnly, 0) != 0) return null;
            using var stop = token.Register(() => sqlite3_interrupt(db));
            token.ThrowIfCancellationRequested();
            if (sqlite3_prepare_v2(db, Query, -1, out statement, 0) != 0 ||
                sqlite3_bind_text(statement, 1, track.Title.Trim(), -1, -1) != 0 ||
                sqlite3_bind_int64(statement, 2, (long)track.Duration.TotalMilliseconds) != 0 ||
                sqlite3_bind_text(statement, 3, track.Artist.Trim(), -1, -1) != 0 ||
                sqlite3_step(statement) != row) return null;
            var id = Marshal.PtrToStringUTF8(sqlite3_column_text(statement, 0));
            return sqlite3_step(statement) == done ? id : null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
        finally
        {
            if (statement != 0) sqlite3_finalize(statement);
            if (db != 0) sqlite3_close(db);
        }
    }

    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out IntPtr db, int flags, IntPtr vfs);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int bytes, out IntPtr statement, IntPtr tail);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_bind_text(IntPtr statement, int index, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, int bytes, IntPtr destructor);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_bind_int64(IntPtr statement, int index, long value);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_step(IntPtr statement);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sqlite3_column_text(IntPtr statement, int index);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_finalize(IntPtr statement);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_close(IntPtr db);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern void sqlite3_interrupt(IntPtr db);
}
