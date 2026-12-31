using System.Windows;
using System.Windows.Media;
using BrimDeck;

internal static class EqualizerRasterChecks
{
    public static void Run(Action<string, bool> check)
    {
        const int width = 27, height = 24;
        byte[] pixels = new byte[width * height * 4];
        var color = Color.FromArgb(211, 87, 126, 211);
        int sampled = EqualizerRaster.Paint(pixels, width, height, [new Rect(1, 0, 4, 24)], 2, color, 1);
        check("Equalizer samples identical straight rows once", sampled == 5);
        foreach (double scale in new[] { 1, 1.25, 1.5, 2 })
        foreach (double phase in new[] { 0, .0625, .37, .875 })
        foreach (double opacity in new[] { 0, .61, 1 })
        {
            double radius = 1.5 * scale;
            Rect[] bars = [new(-.25, phase - 1, 3 * scale, 18.75), new(6 + phase, 1.5, 3 * scale, 24),
                new(9, 3, 2, 2), new(14.25, 7 + phase, 4, 3.5), new(25, 2.5, 4, 19)];
            EqualizerRaster.Paint(pixels, width, height, bars, radius, color, opacity);
            byte[] expected = new byte[pixels.Length];
            foreach (var bar in bars)
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                double coverage = 0, rx = Math.Min(radius, bar.Width / 2), ry = Math.Min(radius, bar.Height / 2);
                for (int sample = 0; sample < 8; sample++)
                {
                    double line = y + (sample + .5) / 8;
                    if (line < bar.Top || line >= bar.Bottom) continue;
                    double distance = Math.Max(0, Math.Max(bar.Top + ry - line, line - (bar.Bottom - ry))) / ry;
                    double inset = rx * (1 - Math.Sqrt(Math.Max(0, 1 - distance * distance)));
                    coverage += Math.Max(0, Math.Min(x + 1, bar.Right - inset) - Math.Max(x, bar.Left + inset)) / 8;
                }
                int alpha = (int)(Math.Min(1, coverage) * (color.A * opacity) + .5);
                if (alpha == 0) continue;
                int at = (y * width + x) * 4;
                expected[at] = (byte)((color.B * alpha + 127) / 255);
                expected[at + 1] = (byte)((color.G * alpha + 127) / 255);
                expected[at + 2] = (byte)((color.R * alpha + 127) / 255);
                expected[at + 3] = (byte)alpha;
            }
            if (!expected.AsSpan().SequenceEqual(pixels)) throw new InvalidOperationException($"Bar pixels differ at {scale}, {phase}, {opacity}");
        }
        check("Equalizer preserves eight-sample pixels across scaling, clipping and overlaps", true);
    }
}
