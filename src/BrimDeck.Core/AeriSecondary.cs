using System.Text.Json;

namespace BrimDeck.Core;

public static partial class AeriLyrics
{
    private sealed record Extra(string Romanization, string Translation);
    private sealed record Sidecar(string?[]? Roman, string?[]? Trans, ulong? LinesHash, string? DetectedLang);

    // Aeri's provider keys are not the serialized enum names. Never search
    // neighbouring providers or derive a filename directly from the JSON.
    private static string? ProviderKey(string? name) => name switch
    {
        "BLyricsRich" => "bLyrics-richsynced",
        "UnisonRich" => "unison-richsynced",
        "BinimumRich" => "binimum-richsynced",
        "UnisonWord" => "unison-wordsynced",
        "PortatoRich" => "portato-richsynced",
        "NeteaseWord" => "netease-wordsynced",
        "LrclibWord" => "lrclib-wordsynced",
        "BLyricsSynced" => "bLyrics-synced",
        "UnisonSynced" => "unison-synced",
        "BinimumSynced" => "binimum-synced",
        "LrclibSynced" => "lrclib-synced",
        "LegatoSynced" => "legato-synced",
        "NeteaseSynced" => "netease-synced",
        "YoutubeSynced" => "yt-synced",
        "OriginalRetimed" => "original-retimed",
        "MusixmatchSaved" or "MusixmatchRich" or "MusixmatchSynced" => "musixmatch-saved",
        "LocalSynced" => "local-synced",
        _ => null
    };

    private static (string Target, string? Fallback) Languages(string root)
    {
        string target = "en";
        string? fallback = null;
        try
        {
            var file = new FileInfo(Path.Combine(root, "app.ron"));
            if (file.Exists && file.Length <= LyricsService.MaxResponseBytes)
            {
                foreach (string line in File.ReadLines(file.FullName))
                {
                    var parts = line.AsSpan().Trim();
                    if (!parts.StartsWith("\"lyric_lang\"" ) && !parts.StartsWith("\"lyric_fallback_lang\"")) continue;
                    var value = parts[(parts.IndexOf(':') + 1)..].Trim().TrimEnd(',').Trim('"').ToString();
                    if (value.Length is < 2 or > 32 || value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_')) continue;
                    if (parts.StartsWith("\"lyric_lang\"")) target = value;
                    else fallback = value;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return (target, fallback);
    }

    private static bool SameLanguage(string? left, string right) =>
        left != null && left.Split('-', '_')[0].Equals(right.Split('-', '_')[0], StringComparison.OrdinalIgnoreCase);

    // Missing, incomplete and stale decorations must leave the primary lyrics intact.
    private static Sidecar? Cached(string prefix, string target, Line?[] lines, ref ulong? hash)
    {
        Sidecar? result = null;
        foreach (string suffix in new[] { "", "_roman_only", "_trans_only" })
        {
            string path = prefix + target + suffix + ".json";
            if (!File.Exists(path)) continue;
            try
            {
                using var file = File.OpenRead(path);
                if (file.Length > LyricsService.MaxResponseBytes) continue;
                var e = JsonSerializer.Deserialize<Sidecar>(file, Json);
                if (e?.Roman?.Length != lines.Length || e.Trans?.Length != lines.Length ||
                    e.LinesHash != (hash ??= LinesHash(lines))) continue;
                if (suffix.Length == 0) return e;
                result = result == null ? e : result with { Trans = e.Trans, DetectedLang = e.DetectedLang };
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { }
        }
        return result;
    }

    private static string? Value(JsonElement item, string key) =>
        item.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? Shipped(JsonElement line, string target)
    {
        if (!line.TryGetProperty("translations", out var list) || list.ValueKind != JsonValueKind.Array) return null;
        string? match = null;
        foreach (var pair in list.EnumerateArray())
        {
            if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() != 2 ||
                pair[0].ValueKind != JsonValueKind.String || pair[1].ValueKind != JsonValueKind.String) continue;
            string? tag = pair[0].GetString();
            if (target.Equals(tag, StringComparison.OrdinalIgnoreCase)) return pair[1].GetString();
            if (SameLanguage(tag, target)) match ??= pair[1].GetString();
        }
        return match;
    }

    private static string Unique(string? text, string original)
    {
        string value = text?.Trim() ?? "";
        return value.Equals(original.Trim(), StringComparison.OrdinalIgnoreCase) ? "" : value;
    }

    private static Dictionary<Line, Extra>? Secondary(string root, string id, MemoryStream data, int source, Line?[] lines)
    {
        // Parse the optional metadata only on demand. Aeri indexes the source
        // before timing sort, removal of instrumental lines and synthesized gaps.
        using var doc = JsonDocument.Parse(data.GetBuffer().AsMemory(0, (int)data.Length));
        var song = doc.RootElement.GetProperty("set").GetProperty("sources")[source];
        var (target, fallback) = Languages(root);
        var language = Value(song, "language");
        if (fallback != null && SameLanguage(language, target)) target = fallback;
        Sidecar? cached = null;
        if (ProviderKey(Value(song, "provider")) is { } provider)
        {
            var prefix = Path.Combine(root, "translations", $"{id}_{provider}_");
            ulong? hash = null;
            cached = Cached(prefix, target, lines, ref hash);
            if (fallback != null && !SameLanguage(target, fallback) && SameLanguage(cached?.DetectedLang, target)
                && Cached(prefix, fallback, lines, ref hash) is { } second && second.Trans!.Any(t => !string.IsNullOrWhiteSpace(t)))
            {
                target = fallback;
                cached = second;
            }
        }
        var result = new Dictionary<Line, Extra>(ReferenceEqualityComparer.Instance);
        int index = -1;
        foreach (var item in song.GetProperty("lines").EnumerateArray())
        {
            int i = ++index;
            if (lines[i] is not { Instrumental: false, Text: { } original } line || string.IsNullOrWhiteSpace(original)) continue;
            var roman = Unique(Value(item, "romanization"), original);
            if (roman.Length == 0) roman = Unique(cached?.Roman?[i], original);
            var translation = Unique(Shipped(item, target) ?? cached?.Trans?[i], original);
            if (translation.Equals(roman, StringComparison.OrdinalIgnoreCase)) translation = "";
            if (roman.Length > 0 || translation.Length > 0) result[line] = new(roman, translation);
        }
        return result;
    }
}
