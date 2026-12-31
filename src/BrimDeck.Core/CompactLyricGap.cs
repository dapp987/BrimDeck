namespace BrimDeck.Core;

// Presentation only. The page, karaoke and provider clocks keep their original timing.
public sealed class CompactLyricGap
{
    public SecondaryLines Secondary { get; private set; }
    private string? _last, _media;
    private bool _browser, _started;
    private long? _until;
    private double _room, _size;

    public void Reset()
    {
        _started = false;
        _room = 0;
        Seek();
    }

    public void Seek()
    {
        _last = null;
        Secondary = default;
        _until = null;
    }

    public long Remaining(long now) => Math.Max(0, (_until ?? now) - now);

    // Null means the normal compact fallback. An empty live browser frame is a gap,
    // whereas a missing browser frame hands control back to the local provider.
    public string? Show(string line, long now, bool browser = false, bool music = true,
        string? media = null, bool seeking = false, SecondaryLines secondary = default)
    {
        if (_browser != browser || _media != media)
        {
            Reset();
            _browser = browser;
            _media = media;
        }
        if (seeking) Seek();
        if (!string.IsNullOrWhiteSpace(line) && line != "♪")
        {
            _started = true;
            _until = null;
            Secondary = secondary;
            return _last = line;
        }
        if (!_started) return null;
        if (_last is not null)
        {
            _until ??= now + 500;
            if (now < _until) return _last;
            Seek();
        }
        return music ? "♪" : "•••";
    }

    // Keep the last width only for silence. A real cue can shrink or grow.
    // The regular layout still applies the monitor and user limits.
    public double Room(double measured, double size)
    {
        if (size != _size) { _size = size; _room = 0; }
        if (_last is not null) _room = measured;
        return _room > 0 ? _room : measured;
    }
}
