using System.Windows;
using System.Windows.Media;

namespace BrimDeck;

internal static class EqualizerRaster
{
    // Return how many rows required the eight coverage samples.
    internal static int Paint(Span<byte> pixels, int width, int height, ReadOnlySpan<Rect> bars,
        double radius, Color color, double opacity)
    {
        int sampledRows = 0;
        pixels.Clear();
        double alpha = color.A * Math.Clamp(opacity, 0, 1);
        Span<double> cover = width <= 512 ? stackalloc double[width] : new double[width];
        foreach (var bar in bars)
        {
            if (bar.Width <= 0 || bar.Height <= 0) continue;
            // A rectangle's corners are no larger than half of it either way (RectangleGeometry).
            double rx = Math.Min(radius, bar.Width / 2), ry = Math.Min(radius, bar.Height / 2);
            int top = Math.Max(0, (int)Math.Floor(bar.Top)), bottom = Math.Min(height, (int)Math.Ceiling(bar.Bottom));
            int left = Math.Max(0, (int)Math.Floor(bar.Left)), right = Math.Min(width, (int)Math.Ceiling(bar.Right));
            if (left >= right) continue;
            // Every full row between the rounded caps has the same eight samples. Compute
            // its coverage once and write only covered pixels, preserving overlapping bars.
            int straightStart = (int)Math.Ceiling(bar.Top + ry);
            int straightEnd = Math.Min(bottom, (int)Math.Floor(bar.Bottom - ry));
            for (int row = top; row < bottom;)
            {
                sampledRows++;
                int end = row >= straightStart && row < straightEnd ? straightEnd : row + 1;
                cover[left..right].Clear();
                int first = width, last = -1;
                // Eight lines through each row of pixels; along a line the cover is exact.
                for (int k = 0; k < 8; k++)
                {
                    double line = row + (k + .5) / 8;
                    if (line < bar.Top || line >= bar.Bottom) continue;
                    double dy = line < bar.Top + ry ? bar.Top + ry - line : line > bar.Bottom - ry ? line - (bar.Bottom - ry) : 0;
                    double inset = dy > 0 && ry > 0 ? rx * (1 - Math.Sqrt(Math.Max(0, 1 - dy / ry * (dy / ry)))) : 0;
                    double from = bar.Left + inset, to = bar.Right - inset;
                    int a = Math.Max(0, (int)Math.Floor(from)), b = Math.Min(width, (int)Math.Ceiling(to));
                    for (int px = a; px < b; px++) cover[px] += Math.Max(0, Math.Min(px + 1, to) - Math.Max(px, from)) / 8;
                    if (a < first) first = a;
                    if (b - 1 > last) last = b - 1;
                }
                for (int px = first; px <= last; px++)
                {
                    int share = (int)(Math.Min(1, cover[px]) * alpha + .5);
                    if (share <= 0) continue;
                    byte blue = (byte)((color.B * share + 127) / 255);
                    byte green = (byte)((color.G * share + 127) / 255);
                    byte red = (byte)((color.R * share + 127) / 255);
                    for (int y = row; y < end; y++)
                    {
                        int at = (y * width + px) * 4;
                        pixels[at] = blue; pixels[at + 1] = green;
                        pixels[at + 2] = red; pixels[at + 3] = (byte)share;
                    }
                }
                row = end;
            }
        }
        return sampledRows;
    }
}
