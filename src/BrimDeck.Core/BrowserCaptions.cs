using System.IO.Pipes;
using System.Text.Json;

namespace BrimDeck.Core;

// The browser owns cue timing. SMTC is used only to identify the matching player and reject stale samples.
public sealed class BrowserCaptions
{
    private sealed record Sample(string Browser, string Session, string Media, long Sequence, long At, string Title,
        string Artist, double Duration, double Position, bool Paused, bool Active, string Text, bool Music = false, bool Seeking = false, string? Romanization = null, string? Translation = null);
    public readonly record struct Cue(string Text, string Media, bool Music, bool Seeking, string Session, long? WaitingSince = null, string? Romanization = null, string? Translation = null);
    private const int LifetimeMs = 1600;
    private const int IndicatorLimitMs = 3250;
    private readonly Dictionary<(string, string), Sample> _latest = [];
    private readonly Queue<(string Browser, string Session, string Media)> _retired = new();
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { RespectRequiredConstructorParameters = true };

    public static string? Player(MediaTrack? track)
    {
        if (track is null) return null;
        // Chromium can append profile components to the Windows app ID.
        if (track.AppId.StartsWith("Brave.", StringComparison.OrdinalIgnoreCase))
        {
            // A package family can share the prefix and display name.
            if (track.AppId.Contains('!')) return null;
            if (!track.AppId.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return "brave";
        }
        string name = MediaAppTarget.ProcessName(track.AppId).ToLowerInvariant();
        if (name is "chrome" or "msedge" or "brave") return name;
        return track.Source switch { "Google Chrome" => "chrome", "Microsoft Edge" => "msedge", "Brave" => "brave", _ => null };
    }

    // Each native browser host keeps one connection open. A broken host releases its slot.
    public Task ListenAsync(string name, CancellationToken token) =>
        Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ServeAsync(name, token)));

    private async Task ServeAsync(string name, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(name, PipeDirection.In, 4, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
                byte[] buffer = new byte[8193];
                int used = 0;
                while (used < buffer.Length)
                {
                    int read = await pipe.ReadAsync(buffer.AsMemory(used), token).ConfigureAwait(false);
                    if (read == 0) break;
                    used += read;
                    int start = 0;
                    while (Array.IndexOf(buffer, (byte)'\n', start, used - start) is >= 0 and var end)
                    {
                        Receive(buffer.AsSpan(start, end - start), DateTimeOffset.UtcNow);
                        start = end + 1;
                    }
                    used -= start;
                    if (start > 0) Array.Copy(buffer, start, buffer, 0, used);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (token.IsCancellationRequested) break;
                await Task.Delay(1000).ConfigureAwait(false);
            }
        }
    }

    // Raised on the pipe thread after publishing a valid, active frame. A reader
    // can sleep between caption sessions without polling a browser with CC off.
    public event Action? Wake;

    public bool HasLiveSamples(DateTimeOffset now)
    {
        long oldest = now.ToUnixTimeMilliseconds() - LifetimeMs;
        lock (_latest)
        {
            foreach (var sample in _latest.Values)
                if (sample.Active && sample.At >= oldest) return true;
            return false;
        }
    }

    public void Receive(ReadOnlySpan<byte> json, DateTimeOffset now)
    {
        if (json.Length is 0 or > 8192) return;
        Sample? sample;
        try { sample = JsonSerializer.Deserialize<Sample>(json, Options); }
        catch (JsonException) { return; }
        long time = now.ToUnixTimeMilliseconds();
        if (sample is not { Browser: "chrome" or "msedge" or "brave", Session.Length: > 0 and <= 128,
            Media.Length: > 0 and <= 128, Sequence: >= 0, Artist: not null, Text: not null, Title: not null }
            || sample.At < time - LifetimeMs || sample.At > time + 250
            || !double.IsFinite(sample.Duration) || !double.IsFinite(sample.Position)
            || sample.Duration < 0 || sample.Position < 0) return;

        lock (_latest)
        {
            var key = (sample.Browser, sample.Session);
            // An idle tab can outlive its cached sample. Never revive a retired
            // generation when a delayed frame is the first one after eviction.
            if (!_latest.TryGetValue(key, out var previous))
            {
                if (_retired.Contains((sample.Browser, sample.Session, sample.Media))) return;
            }
            else
            {
                if (sample.Sequence <= previous.Sequence || sample.At < previous.At) return;
                if (previous.Media != sample.Media)
                {
                    if (_retired.Contains((sample.Browser, sample.Session, sample.Media))) return;
                    _retired.Enqueue((previous.Browser, previous.Session, previous.Media));
                    if (_retired.Count > 64) _retired.Dequeue();
                }
            }
            if (_latest.Count >= 32 && !_latest.ContainsKey(key))
                _latest.Remove(_latest.MinBy(pair => pair.Value.At).Key);
            // Keep the sequence number of a closed session to reject late arrivals.
            _latest[key] = sample.Active ? sample : sample with { Text = "", Title = "", Artist = "", Romanization = null, Translation = null };
        }
        if (sample.Active) Wake?.Invoke();
    }

    // null means use the regular lyrics provider. An empty caption is a deliberate gap.
    public string? Current(MediaTrack track, DateTimeOffset now, long since = 0) => Match(track, now, since)?.Text;

    // Resolve text and presentation hints in one pass. Never borrow a flag from another tab.
    public Cue? Match(MediaTrack track, DateTimeOffset now, long since = 0, Cue? previous = null)
    {
        if (track.State is not (MediaState.Playing or MediaState.Paused) || Player(track) is not { } player
            || string.IsNullOrWhiteSpace(track.Title)) return null;
        long time = now.ToUnixTimeMilliseconds();
        Cue? match = null, gap = null;
        lock (_latest)
        {
            foreach (var (key, sample) in _latest)
                if (sample.At < time - IndicatorLimitMs) _latest.Remove(key);
            foreach (var sample in _latest.Values)
            {
                if (!sample.Active || sample.Browser != player || sample.At < since
                    || sample.At > time + 250
                    || !Same(sample.Title, track.Title)
                    || sample.Artist.Length > 0 && track.Artist.Length > 0 && !Same(sample.Artist, track.Artist)
                    || sample.Duration > 0 && track.Duration > TimeSpan.Zero && Math.Abs(sample.Duration - track.Duration.TotalSeconds) > 2)
                    continue;
                double elapsed = track.Advancing ? (time - sample.At) / 1000d * track.Rate : 0;
                if (sample.At < time - LifetimeMs || sample.Paused != (track.State == MediaState.Paused) ||
                    track.HasTimeline && Math.Abs(track.Position(now).TotalSeconds - sample.Position - elapsed) > 1.25)
                {
                    // The tab can report a seek before Windows, or miss a heartbeat.
                    // Only carry a gap across the same tab and media, never its words.
                    if (previous is { } prior && prior.Session == sample.Session && prior.Media == sample.Media)
                    {
                        long start = prior.WaitingSince ?? time;
                        if (time - start <= LifetimeMs)
                            gap = prior with { Text = "", Seeking = true, WaitingSince = start, Romanization = null, Translation = null };
                    }
                    continue;
                }
                if (match is not null) return null; // Indistinguishable tabs.
                match = new Cue(sample.Text.Trim(), sample.Media, sample.Music, sample.Seeking, sample.Session, null, sample.Romanization, sample.Translation);
            }
        }
        return match ?? gap;
    }

    private static bool Same(string a, string b) => a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase);
}
