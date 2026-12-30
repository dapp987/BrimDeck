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
    private string? _browserCaption;
    private long _captionsSince;

    // Leave provider lookups running so that turning off CC can restore their result immediately.
    private void ObserveCaptions(bool enabled)
    {
        if (!enabled || BrowserCaptions.Player(_mediaTrack) is null)
        {
            _captionTick?.Stop();
            if (_captions is not null) _app.CloseCaptions();
            _captions = null;
            _browserCaption = null;
            return;
        }
        if (_captions is null)
        {
            _captions = _app.OpenCaptions();
            _captionTick ??= new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background,
                (_, _) => RefreshCaption(), Dispatcher);
            _captionTick.Start();
        }
        _captionsSince = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        _browserCaption = null;
    }

    private void RefreshCaption()
    {
        string? next = _mediaTrack is { } track && _providerLyrics.Source != LyricsService.LocalSource
            && _seekPreview.Pending is null && string.IsNullOrWhiteSpace(track.EmbeddedLyrics)
            ? _captions?.Current(track, DateTimeOffset.UtcNow, _captionsSince) : null;
        if (next == _browserCaption) return;
        bool changedForm = next is null || _browserCaption is null;
        _browserCaption = next;
        if (!changedForm) { UpdateMusicPosition(); return; }
        _seekPreviewAt = null;
        _musicRenderKey = "";
        if (IsMusicPage) RenderMusic();
        if (CompactLyrics) RenderCompact();
    }
}
