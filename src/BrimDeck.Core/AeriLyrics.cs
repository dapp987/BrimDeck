using System.IO.Compression;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace BrimDeck.Core;

// Aeri publishes the video ID only through its optional local Stream Deck interface.
// Read one snapshot per lookup. Neither the socket nor the cache is a playback clock.
public static class AeriLyrics
{
    public const string Source = "Aeri";
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private sealed record Snapshot(string? Id, string? Title, string? Artist, long Duration);
    private sealed record Entry(int Version, string? VideoId, LyricSet? Set);
    private sealed record LyricSet(Song?[]? Sources);
    private sealed record Song(string? Sync, Line?[]? Lines);
    private sealed record Line(int Start, int Dur, string? Text, bool Instrumental, Part?[]? Parts);
    private sealed record Part(int Start, int Dur, string? Text, bool Bg);

    // Parts can include simultaneous backing vocals or different whitespace. Only
    // highlight when each range maps to the displayed line in reading order.
    private static List<LyricWord>? Words(Line line, string text)
    {
        if (line.Parts is not { Length: > 0 } parts) return null;
        var words = new List<LyricWord>();
        int offset = 0, previous = 0;
        foreach (var part in parts)
        {
            if (part is null || part.Bg) continue;
            if (part.Start < previous || part.Dur < 0 || string.IsNullOrEmpty(part.Text)
                || !text.AsSpan(offset).StartsWith(part.Text, StringComparison.Ordinal)) return null;
            previous = part.Start;
            offset += part.Text.Length;
            words.Add(new(part.Start / 1000d, part.Text.Length, part.Dur / 1000d));
        }
        return offset == text.Length ? words : null;
    }

    public static bool IsAeri(MediaTrack track) => Matches(track.AppId) || Matches(track.Source);
    private static bool Matches(string app) =>
        Path.GetFileName(app).ToLowerInvariant() is "ytm-rs" or "ytm-rs.exe" or "aeri" or "aeri.exe";

    internal static async Task<Lyrics?> FindAsync(MediaTrack track, CancellationToken token, (int Port, string Root)? endpoint)
    {
        if (!IsAeri(track) || track.State == MediaState.Stopped) return null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(900));
        try
        {
            using var socket = new ClientWebSocket();
            socket.Options.Proxy = null;
            await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{endpoint?.Port ?? 26540}"), timeout.Token).ConfigureAwait(false);
            var buffer = new byte[128 * 1024];
            int length = 0;
            while (length < buffer.Length)
            {
                var part = await socket.ReceiveAsync(buffer.AsMemory(length), timeout.Token).ConfigureAwait(false);
                if (part.MessageType != WebSocketMessageType.Text) return null;
                length += part.Count;
                if (!part.EndOfMessage) continue;
                string root = endpoint?.Root ?? Environment.GetEnvironmentVariable("YTM_DATA_DIR")
                    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ytm-rs", "data");
                var result = Read(track, Encoding.UTF8.GetString(buffer, 0, length), root);
                timeout.Token.ThrowIfCancellationRequested();
                return result;
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        catch (WebSocketException) { token.ThrowIfCancellationRequested(); }
        return null;
    }

    internal static Lyrics? Read(MediaTrack track, string snapshot, string root)
    {
        Snapshot? current;
        try { current = JsonSerializer.Deserialize<Snapshot>(snapshot, Json); }
        catch (JsonException) { return null; }
        if (current?.Id is not { Length: > 0 and <= 32 } id || id.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_')
            || string.IsNullOrWhiteSpace(track.Title) || current.Title?.Trim() != track.Title.Trim()
            || current.Artist?.Trim() != track.Artist.Trim()
            || current.Duration > 0 && track.Duration > TimeSpan.Zero && Math.Abs(current.Duration - track.Duration.TotalSeconds) > 2)
            return null;

        return Load(Path.Combine(root, "lyrics_custom", id + ".json.gz"), id, true)
            ?? Load(Path.Combine(root, "lyrics_cache", id + "-0.json.gz"), id, false)
            ?? Load(Path.Combine(root, "lyrics_cache", id + "-1.json.gz"), id, false);
    }

    private static Lyrics? Load(string file, string id, bool custom)
    {
        try
        {
            if (!File.Exists(file)) return null;
            using var stream = File.OpenRead(file);
            if (stream.Length > LyricsService.MaxResponseBytes) return null;
            using var gzip = new GZipStream(stream, CompressionMode.Decompress);
            using var data = new MemoryStream();
            byte[] buffer = new byte[8192];
            int size;
            while ((size = gzip.Read(buffer)) > 0)
            {
                if (data.Length + size > LyricsService.MaxResponseBytes) return null;
                data.Write(buffer, 0, size);
            }
            data.Position = 0;
            var entry = JsonSerializer.Deserialize<Entry>(data, Json);
            if (entry?.VideoId != id || entry.Version is not (1 or 2) || custom && entry.Version != 1
                || entry.Set?.Sources is not { } sources) return null;
            foreach (var song in sources)
            {
                if (song?.Sync is not ("Line" or "Word") || song.Lines is null) continue;
                var lines = new List<LyricLine>();
                long end = 0;
                foreach (var line in song.Lines.OfType<Line>().OrderBy(l => l.Start))
                {
                    if (line.Start < 0 || line.Dur < 0 || line.Instrumental || string.IsNullOrWhiteSpace(line.Text)) continue;
                    if (end > 0 && end < line.Start) lines.Add(new(end / 1000d, ""));
                    string text = line.Text.Trim();
                    lines.Add(new(line.Start / 1000d, text, song.Sync == "Word" ? Words(line, text) : null));
                    end = line.Dur == 0 ? 0 : (long)line.Start + line.Dur;
                }
                if (end > 0) lines.Add(new(end / 1000d, ""));
                if (lines.Count > 0) return new(lines, true, Source);
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidDataException or UnauthorizedAccessException) { }
        return null;
    }
}
