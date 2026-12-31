using System.IO;

namespace BrimDeck.Core;

public static partial class LocalLyricFiles
{
    // Read only companions beside the chosen local file. Never match by row
    // number: a missing intro, verse or blank cue must not shift later rows.
    internal static Lyrics? LoadWithSecondary(string path, double duration, string source)
    {
        var original = Load(path, duration, source);
        if (original is not { Synced: true, Instrumental: false }) return original;
        Dictionary<double, string>? Read(string suffix)
        {
            var file = Path.ChangeExtension(path, suffix);
            if (!File.Exists(file)) return null;
            try
            {
                if (LoadLrc(file, duration, source) is not { Synced: true } lyrics) return null;
                var index = new Dictionary<double, string>();
                foreach (var line in lyrics.Lines)
                    if (!index.TryAdd(line.Seconds, line.Text)) index[line.Seconds] = "";
                return index;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            { return null; }
        }
        var roman = Read("roman.lrc");
        var trans = Read("translation.lrc");
        if (roman is null && trans is null) return original;
        return original with
        {
            Lines = original.Lines.Select(line => string.IsNullOrWhiteSpace(line.Text) ? line : line with
            {
                Romanization = roman?.GetValueOrDefault(line.Seconds) ?? line.Romanization,
                Translation = trans?.GetValueOrDefault(line.Seconds) ?? line.Translation
            }).ToArray()
        };
    }
}
