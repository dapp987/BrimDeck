using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace BrimDeck.Core;

public static partial class AeriLyrics
{
    public const string Source = "Aeri";
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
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

    internal static async Task<Lyrics?> FindAsync(MediaTrack track, CancellationToken token, string? dataDirectory, bool secondary = false)
    {
        if (!OperatingSystem.IsWindows() || !IsAeri(track) || track.State == MediaState.Stopped ||
            string.IsNullOrWhiteSpace(track.Title) || string.IsNullOrWhiteSpace(track.Artist) || track.Duration <= TimeSpan.Zero)
            return null;
        string root = dataDirectory ?? Environment.GetEnvironmentVariable("YTM_DATA_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ytm-rs", "data");
        var result = await Task.Run(() =>
        {
            string? id = AeriHistory.Match(Path.Combine(root, "history.db"), track, token);
            token.ThrowIfCancellationRequested();
            return id == null ? null : ReadCache(root, id, secondary);
        }, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return result;
    }

    internal static Lyrics? ReadCache(string root, string id, bool secondary = false)
    {
        if (id.Length is 0 or > 32 || id.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_')) return null;
        return Load(root, Path.Combine(root, "lyrics_custom", id + ".json.gz"), id, true, secondary)
            ?? Load(root, Path.Combine(root, "lyrics_cache", id + "-0.json.gz"), id, false, secondary)
            ?? Load(root, Path.Combine(root, "lyrics_cache", id + "-1.json.gz"), id, false, secondary);
    }

    private static Lyrics? Load(string root, string file, string id, bool custom, bool secondary)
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
            for (int source = 0; source < sources.Length; source++)
            {
                var song = sources[source];
                if (song?.Sync is not ("Line" or "Word") || song.Lines is null) continue;
                var extras = secondary ? Secondary(root, id, data, source, song.Lines) : null;
                var lines = new List<LyricLine>();
                long end = 0;
                foreach (var line in song.Lines.OfType<Line>().OrderBy(l => l.Start))
                {
                    if (line.Start < 0 || line.Dur < 0 || line.Instrumental || string.IsNullOrWhiteSpace(line.Text)) continue;
                    if (end > 0 && end < line.Start) lines.Add(new(end / 1000d, ""));
                    string text = line.Text.Trim();
                    var extra = extras?.GetValueOrDefault(line);
                    lines.Add(new(line.Start / 1000d, text, song.Sync == "Word" ? Words(line, text) : null,
                        extra?.Translation ?? "") { Romanization = extra?.Romanization ?? "" });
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
