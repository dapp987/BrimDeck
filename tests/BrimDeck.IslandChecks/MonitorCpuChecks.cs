using System.Collections;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BrimDeck;
using BrimDeck.Core;

internal static class MonitorCpuChecks
{
    private sealed class Cores(double usage) : IReadOnlyList<CoreSample>
    {
        public int Reads;
        public int Count => 16;
        public CoreSample this[int index]
        {
            get
            {
                Reads++;
                return new CoreSample(index, 0, CoreTier.Performance, index + 1, usage, 2000d, 4000);
            }
        }
        public IEnumerator<CoreSample> GetEnumerator() => Enumerable.Range(0, Count).Select(i => this[i]).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public static int Run()
    {
        var colors = MonitorThemeColors.Strip(new DeckSettings(), PanelTheme.Main);
        var strip = new MonitorStrip([new CompactReading { Item = CompactMonitorItems.Cpu, ShowValue = false }],
            colors, 1, false, new StripPresence(), 1);
        int width = (int)Math.Ceiling(strip.PreferredWidth);
        int height = (int)Math.Ceiling(strip.Height);
        byte[] Draw(Cores cores)
        {
            strip.Update(new MonitorSnapshot(DateTimeOffset.Now, 2, new CpuSample(cores, 3000d),
                new MemorySample(100, 81, 10, 100), new NetworkSample(0, 0), new GpuSample(.5, 0),
                Reading<ProcessList>.Unavailable("check")), false);
            strip.Measure(new Size(width, height));
            strip.Arrange(new Rect(0, 0, width, height));
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(strip);
            byte[] pixels = new byte[width * height * 4];
            bitmap.CopyPixels(pixels, width * 4, 0);
            return pixels;
        }

        var low = new Cores(.25);
        var high = new Cores(.95);
        var first = Draw(low);
        var second = Draw(high);
        Console.WriteLine($"Core reads per sample: {low.Reads}, {high.Reads}");
        if (first.SequenceEqual(second) || low.Reads != low.Count || high.Reads != high.Count) return 1;
        Console.WriteLine("PASS: Compact CPU dial reads each core once per snapshot and refreshes on change");
        return 0;
    }
}
