using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace BrimDeck.Core;

// limusic stores the playback identity and the selected lyric in different tables.
// Match before inspecting the lyric. A missing cache for one version must not make
// another version of the same song appear unique.
public static class LimusicLyrics
{
    public const string Source = "limusic";

    public static bool IsLimusic(MediaTrack track) => Matches(track.AppId) || Matches(track.Source);

    private static bool Matches(string app) => Path.GetFileName(app).ToLowerInvariant() is
        "com.limusic.desktop" or "limusic-app" or "limusic-app.exe" or "limusic" or "limusic.exe";

    internal static Task<Lyrics?> FindAsync(MediaTrack track, CancellationToken token, bool secondary = false) =>
        ReadAsync(track, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "com.limusic.desktop", "limusic.sqlite"), token, secondary);

    internal static async Task<Lyrics?> ReadAsync(MediaTrack track, string file, CancellationToken token, bool secondary)
    {
        if (!OperatingSystem.IsWindows() || !IsLimusic(track) || track.State == MediaState.Stopped ||
            string.IsNullOrWhiteSpace(track.Title) || string.IsNullOrWhiteSpace(track.Artist) ||
            track.Title.Contains('\0') || track.Artist.Contains('\0') || track.Duration <= TimeSpan.Zero) return null;
        var found = await Task.Run(() =>
        {
            string? data = Match(file, track, token);
            token.ThrowIfCancellationRequested();
            if (data is null) return null;
            try { return Parse(data, secondary, token); }
            catch (JsonException) { return null; }
        }, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return found;
    }

    private const string Query = """
        SELECT json_extract(s.song_json, '$.duration'), c.lyrics
        FROM listen_songs s LEFT JOIN lyrics_cache c ON c.video_id = s.video_id
        WHERE CASE WHEN json_valid(s.song_json) THEN
            json_extract(s.song_json, '$.title') = ?1 AND
            json_extract(s.song_json, '$.artists') = ?2 AND
            json_extract(s.song_json, '$.video_id') = s.video_id END
        LIMIT 25
        """;

    private static string? Match(string file, MediaTrack track, CancellationToken token)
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
                sqlite3_bind_text(statement, 2, track.Artist.Trim(), -1, -1) != 0) return null;

            string? match = null;
            for (int i = 0; i < 25; i++)
            {
                int result = sqlite3_step(statement);
                if (result == done) return match;
                if (result != row) return null;
                string? duration = Column(statement, 0, 12);
                if (!TimeSpan.TryParseExact(duration, [@"m\:ss", @"mm\:ss", @"h\:mm\:ss", @"hh\:mm\:ss"],
                        CultureInfo.InvariantCulture, out var time) || time <= TimeSpan.Zero ||
                    Math.Abs((time - track.Duration).TotalSeconds) > 2) continue;
                if (match is not null) return null;
                match = Column(statement, 1, LyricsService.MaxResponseBytes);
                if (match is null) return null;
            }
            return null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
        finally
        {
            if (statement != 0) sqlite3_finalize(statement);
            if (db != 0) sqlite3_close(db);
        }
    }

    private static string? Column(IntPtr statement, int index, int limit)
    {
        var value = sqlite3_column_text(statement, index);
        int size = sqlite3_column_bytes(statement, index);
        return value != 0 && size > 0 && size <= limit ? Marshal.PtrToStringUTF8(value, size) : null;
    }

    private static string Text(JsonElement element, string key) =>
        element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!.Trim() : "";

    private static int? Time(JsonElement element, string key) =>
        element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out int ms) && ms >= 0 ? ms : null;

    private static List<LyricWord>? Words(JsonElement line, string text, int start)
    {
        if (!line.TryGetProperty("words", out var words) || words.ValueKind != JsonValueKind.Array) return null;
        var parts = new List<LyricWord>();
        int offset = 0, previous = start;
        foreach (var part in words.EnumerateArray())
        {
            if (part.ValueKind != JsonValueKind.Object ||
                part.TryGetProperty("bg", out var bg) && bg.ValueKind == JsonValueKind.True ||
                Time(part, "start_ms") is not { } at || at < previous ||
                Time(part, "end_ms") is not { } until || until < at ||
                !part.TryGetProperty("text", out var value) || value.ValueKind != JsonValueKind.String ||
                value.GetString() is not { Length: > 0 } fragment ||
                !text.AsSpan(offset).StartsWith(fragment, StringComparison.Ordinal)) return null;
            parts.Add(new(at / 1000d, fragment.Length, (until - at) / 1000d));
            offset += fragment.Length;
            previous = at;
        }
        return offset == text.Length ? parts : null;
    }
    private static Lyrics? Parse(string data, bool secondary, CancellationToken token)
    {
        using var doc = JsonDocument.Parse(data);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("synced", out var synced) || synced.ValueKind != JsonValueKind.True ||
            root.TryGetProperty("instrumental", out var instrumental) && instrumental.ValueKind == JsonValueKind.True ||
            !root.TryGetProperty("lines", out var lines) || lines.ValueKind != JsonValueKind.Array) return null;
        var result = new List<LyricLine>();
        int end = 0;
        foreach (var line in lines.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (line.ValueKind != JsonValueKind.Object || Time(line, "time_ms") is not { } start) continue;
            string text = Text(line, "text");
            if (text.Length == 0)
            {
                if (result.Count > 0 && result[^1].Text.Length > 0)
                    result.Add(new((end > 0 ? Math.Min(start, end) : start) / 1000d, ""));
                end = 0;
                continue;
            }
            if (end > 0 && end < start) result.Add(new(end / 1000d, ""));
            result.Add(new LyricLine(start / 1000d, text, Words(line, text, start), secondary ? Text(line, "translation") : "")
                { Romanization = secondary ? Text(line, "romanized") : "" });
            end = Time(line, "end_time_ms") is { } finish && finish > start ? finish : 0;
        }
        if (end > 0) result.Add(new(end / 1000d, ""));
        return result.Count == 0 ? null : new Lyrics(result, true, Source);
    }

    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out IntPtr db, int flags, IntPtr vfs);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int bytes, out IntPtr statement, IntPtr tail);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_bind_text(IntPtr statement, int index, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, int bytes, IntPtr destructor);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_step(IntPtr statement);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sqlite3_column_text(IntPtr statement, int index);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_column_bytes(IntPtr statement, int index);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_finalize(IntPtr statement);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_close(IntPtr db);
    [DllImport("winsqlite3", CallingConvention = CallingConvention.Cdecl)]
    private static extern void sqlite3_interrupt(IntPtr db);
}
