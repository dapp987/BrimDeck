using System.Windows.Threading;
using BrimDeck.Core;

namespace BrimDeck;

public partial class App
{
    // A separate island can run on each display. Share one listener for the process.
    private BrowserCaptions? _browserCaptions;
    private CancellationTokenSource? _captionLifetime;
    private int _captionReaders;

    internal BrowserCaptions OpenCaptions()
    {
        _captionReaders++;
        if (_browserCaptions is not null) return _browserCaptions;
        _captionLifetime = CancellationTokenSource.CreateLinkedTokenSource(Lifetime.Token);
        _browserCaptions = new BrowserCaptions();
        _ = _browserCaptions.ListenAsync("BrimDeck.Lyrics.v1", _captionLifetime.Token);
        return _browserCaptions;
    }

    internal void CloseCaptions()
    {
        if (--_captionReaders != 0) return;
        _captionLifetime?.Cancel();
        _captionLifetime?.Dispose();
        _captionLifetime = null;
        _browserCaptions = null;
    }
}

public partial class MainWindow
{
    private BrowserCaptions? _captions;
    private DispatcherTimer? _captionTick;
    private int _captionAwake;
    private BrowserCaptions.Cue? _browserCue;
    private string? _browserCaption => _browserCue?.Text;
    private bool BrowserMusic => _browserCue?.Music == true;
    private string? BrowserMedia => _browserCue?.Media;
    private bool BrowserSeeking => _browserCue?.Seeking == true;
    private long _captionsSince;

    // Leave provider lookups running so that turning off CC can restore their result immediately.
    private void ObserveCaptions(bool enabled)
    {
        if (!enabled || BrowserCaptions.Player(_mediaTrack) is null)
        {
            _captionTick?.Stop();
            if (_captions is not null)
            {
                _captions.Wake -= WakeCaptions;
                _app.CloseCaptions();
            }
            Interlocked.Exchange(ref _captionAwake, 0);
            _captions = null;
            _browserCue = null;
            return;
        }
        if (_captions is null)
        {
            _captions = _app.OpenCaptions();
            _captions.Wake += WakeCaptions;
            if (_captions.HasLiveSamples(DateTimeOffset.UtcNow)) WakeCaptions();
        }
        _captionsSince = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        _browserCue = null;
    }

    // Coalesce bursts from all tabs. Only the first frame after idle posts UI work.
    private void WakeCaptions()
    {
        if (Interlocked.Exchange(ref _captionAwake, 1) != 0) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (_captions is null)
            {
                Interlocked.Exchange(ref _captionAwake, 0);
                return;
            }
            _captionTick ??= new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background,
                (_, _) => TickCaptions(), Dispatcher);
            _captionTick.Start();
            TickCaptions();
        }, DispatcherPriority.Background);
    }

    private void TickCaptions()
    {
        var now = DateTimeOffset.UtcNow;
        RefreshCaption(now);
        if (_browserCue is not null || _captions is not { } source || source.HasLiveSamples(now)) return;
        _captionTick?.Stop();
        Interlocked.Exchange(ref _captionAwake, 0);
        // A pipe write can race the last tick, before the wake flag was released.
        if (source.HasLiveSamples(DateTimeOffset.UtcNow)) WakeCaptions();
    }

    private void RefreshCaption(DateTimeOffset? at = null)
    {
        var next = _mediaTrack is { } track && _providerLyrics.Source != LyricsService.LocalSource
            && _seekPreview.Pending is null && string.IsNullOrWhiteSpace(track.EmbeddedLyrics)
            ? _captions?.Match(track, at ?? DateTimeOffset.UtcNow, _captionsSince, _browserCue) : null;
        if (next == _browserCue) return;
        bool changedForm = next is null || _browserCaption is null;
        _browserCue = next;
        if (!changedForm) { UpdateMusicPosition(); return; }
        _seekPreviewAt = null;
        _musicRenderKey = "";
        if (IsMusicPage) RenderMusic();
        if (CompactLyrics) RenderCompact();
    }
}
