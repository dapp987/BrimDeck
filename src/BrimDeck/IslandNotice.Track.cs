using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using BrimDeck.Core;
using BrimDeck.Core.Notices;

namespace BrimDeck;

internal sealed partial class IslandNotice
{
    private Canvas? _showcase;
    private Rect _compactBounds;

    internal (Rect Bounds, Canvas Content) TrackShowcase(TrackNoticeContent track, DipRect work, Rect rest, double scale, double inset)
    {
        BrowserLabel Label(string value, bool secondary)
        {
            var line = new BrowserLabel
            {
                Text = value, FontFamily = UI.PanelFont, FontSize = (secondary ? 11.5 : 13.5) * scale,
                FontWeight = secondary ? FontWeights.Normal : FontWeights.SemiBold,
                Foreground = UI.Brush(secondary ? _look.Secondary : _look.Primary), TextWrapping = TextWrapping.NoWrap
            };
            Directed(line);
            line.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return line;
        }

        string artist = TrackNoticeLayout.Artist(track.Title, track.Artist);
        var title = Label(track.Title.Trim(), false);
        var subtitle = artist.Length > 0 ? Label(artist, true) : null;
        double width = Math.Max(title.DesiredSize.Width, subtitle?.DesiredSize.Width ?? 0);
        double height = title.DesiredSize.Height + (subtitle?.DesiredSize.Height ?? 0);
        inset = Math.Max(inset, 14 * scale);
        var box = TrackNoticeLayout.Fit(new(rest.X, rest.Y, rest.Width, rest.Height), work, scale, inset, width, height, subtitle != null);
        var content = new Canvas { Width = box.Width, Height = box.Height };
        double cover = TrackNoticeLayout.Cover(scale, subtitle != null), gap = TrackNoticeLayout.Gap(scale);
        if (box.Width < 2 * inset + cover + gap + 36 * scale) cover = gap = 0;
        double room = Math.Max(0, box.Width - 2 * inset - cover - gap);
        double left = inset + Math.Max(0, (room - width) / 2);
        if (cover > 0)
        {
            var picture = MusicVisuals.Cover(track.Cover, cover, Math.Round(cover * .22), look: _deck.Look);
            Canvas.SetLeft(picture, left);
            Canvas.SetTop(picture, (box.Height - cover) / 2);
            content.Children.Add(picture);
        }
        double top = (box.Height - height) / 2;
        void Add(BrowserLabel line)
        {
            var slot = new ClipCanvas { Width = Math.Min(room, Math.Ceiling(width)), Height = line.DesiredSize.Height, ClipToBounds = true };
            Canvas.SetLeft(slot, left + cover + gap);
            Canvas.SetTop(slot, top);
            top += slot.Height;
            if (!MotionAllowed && line.DesiredSize.Width > room)
            {
                line.Width = room;
                line.TextTrimming = TextTrimming.CharacterEllipsis;
            }
            slot.Children.Add(line);
            content.Children.Add(slot);
        }
        Add(title);
        if (subtitle != null) Add(subtitle);
        AutomationProperties.SetName(content, subtitle == null ? title.Text : title.Text + ", " + artist);
        return (new Rect(box.X, box.Y, box.Width, box.Height), content);
    }

    private void ShowTrackRows(Canvas content)
    {
        _content.Children.Add(content);
        if (!MotionAllowed) return;
        foreach (var slot in content.Children.OfType<ClipCanvas>())
        {
            var line = (TextBlock)slot.Children[0];
            double travel = line.DesiredSize.Width - slot.Width;
            if (travel > 0) Scroll(line, travel, travel / (32 * _shape.Scale));
        }
    }

    // Animate the already measured surface, leaving WPF layout and the compact row
    // untouched. Scale about its top edge and translate for islands near a screen edge.
    private void MoveShowcase(Rect from, bool returning)
    {
        if (!MotionAllowed || _showcase == null) return;
        var resize = new ScaleTransform(1, 1, _island.X, _island.Y);
        var slide = new TranslateTransform();
        _stage.RenderTransform = new TransformGroup { Children = { resize, slide } };
        void Move(Animatable target, DependencyProperty property, double compact, double full)
        {
            var time = TimeSpan.FromMilliseconds(returning ? FadeOut : FadeIn);
            var animation = new DoubleAnimation(returning ? full : compact, returning ? compact : full, time)
            {
                EasingFunction = !returning && _item?.Style?.EffectiveMotion == NoticeShapeMotion.Rebound
                    ? new BackEase { Amplitude = .55, EasingMode = EasingMode.EaseOut }
                    : new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            LimitFrames(animation);
            target.BeginAnimation(property, animation);
        }
        Move(resize, ScaleTransform.ScaleXProperty, from.Width / _island.Width, 1);
        Move(resize, ScaleTransform.ScaleYProperty, from.Height / _island.Height, 1);
        Move(slide, TranslateTransform.XProperty, from.X - _stageRect.X - _island.X, 0);
        Move(slide, TranslateTransform.YProperty, from.Y - _stageRect.Y - _island.Y, 0);
    }
}
