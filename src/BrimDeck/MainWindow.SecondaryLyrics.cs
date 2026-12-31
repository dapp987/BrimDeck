using System.Windows;
using System.Windows.Controls;
using BrimDeck.Core;

namespace BrimDeck;

public partial class MainWindow
{
    private SecondaryLines _secondary;
    private int _appliedSecondaryRows;
    private MusicMarquee? _firstExtra, _secondExtra;
    private int SecondaryRows => Settings.MusicSecondaryLyrics && CompactTextMode == CompactMusicText.Lyrics
        && EffectiveStyle != CompactStyle.Line && !CompactColumnMode ? _secondary.Count : 0;

    private bool RefreshSecondary(MediaTrack track, string primary)
    {
        if (!Settings.MusicSecondaryLyrics || !CompactLyrics || _trackInPart || PausedHides(PausedMusicHide.Text)
            || _seekPreview.Pending is not null || BrowserSeeking || primary.Length == 0 || primary == "♪")
            return SetSecondary(default);
        var current = CurrentLyricWindow(track, track.Position(DateTimeOffset.UtcNow), 0, 0);
        return SetSecondary(current.Current == primary ? current.Secondary(Settings) : default);
    }

    private bool SetSecondary(SecondaryLines value)
    {
        if (_secondary == value) return false;
        int previous = _secondary.Count;
        _secondary = value;
        if (previous != value.Count)
        {
            _firstExtra = _secondExtra = null;
            QueueCompactFit();
            return true;
        }
        if (_firstExtra is not null) SetCompactLine(_firstExtra, value.First);
        if (_secondExtra is not null) SetCompactLine(_secondExtra, value.Second);
        return TextFollowsLength;
    }

    private FrameworkElement StackLyrics(MusicMarquee title, double room, CompactMusicLayout layout, double scale)
    {
        double height = Math.Ceiling(16 * scale);
        MusicMarquee Extra(string text, double opacity) => new()
        {
            Width = room, Height = height, Text = text, FontSize = Math.Min(height * .8, layout.TextFont * .8),
            EdgeWidth = layout.TextEdge, ScrollAllowed = layout.TextScrolls, Laps = true,
            Opacity = opacity, Backdrop = MarqueeBackdrop(compact: true), InkFade = MarqueeInkFade(compact: true)
        };
        var stack = new StackPanel { Width = room, Height = title.Height + _secondary.Depth(scale) };
        stack.Children.Add(title);
        stack.Children.Add(_firstExtra = Extra(_secondary.First, .80));
        if (_secondary.Count == 2) stack.Children.Add(_secondExtra = Extra(_secondary.Second, .72));
        return stack;
    }
}
