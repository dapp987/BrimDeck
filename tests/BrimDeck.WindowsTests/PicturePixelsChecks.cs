using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BrimDeck.Native;

// The same picture in files of different kinds is the same picture; one pixel changed makes another.
internal static class PicturePixelsChecks
{
    public static void Run(Action<string, bool> check)
    {
        RasterCache(check);
        const int width = 300, height = 1200;
        var pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4) { pixels[i] = (byte)(i / 4 % 251); pixels[i + 1] = (byte)(i / 4 / width); pixels[i + 2] = 200; pixels[i + 3] = 255; }
        var opaque = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);

        var clear = (byte[])pixels.Clone();
        for (int i = 3; i < clear.Length; i += 4) clear[i] = 0;
        var transparent = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, clear, width * 4);

        var changed = (byte[])pixels.Clone();
        changed[(1100 * width + 250) * 4 + 1] ^= 1;
        var marked = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, changed, width * 4);

        byte[] png = Encode(new PngBitmapEncoder(), opaque);
        byte[] interlaced = Encode(new PngBitmapEncoder { Interlace = PngInterlaceOption.On }, opaque);
        byte[] bmp = Encode(new BmpBitmapEncoder(), new FormatConvertedBitmap(opaque, PixelFormats.Bgr24, null, 0));

        check("Pictures: the same pixels in PNG files encoded differently, and in a BMP, are the same picture",
            !png.AsSpan().SequenceEqual(interlaced) && PicturePixels.Same(png, interlaced) && PicturePixels.Same(png, bmp) && PicturePixels.Same(png, opaque));
        check("Pictures: alpha is left out", PicturePixels.Same(png, transparent));
        check("Pictures: one channel of one pixel changed, near the end, makes another picture",
            !PicturePixels.Same(png, marked) && !PicturePixels.Same(png, Encode(new PngBitmapEncoder(), marked)));
        check("Pictures: another size, or a file that is not a picture, is not the same",
            !PicturePixels.Same(png, BitmapSource.Create(width, height - 1, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4))
            && !PicturePixels.Same(png, [1, 2, 3, 4]));
    }

    private static void RasterCache(Action<string, bool> check)
    {
        // Use one prepared bitmap to isolate the cost of inserting different text keys into a full cache.
        var image = BitmapSource.Create(128, 16, 96, 96, PixelFormats.Bgra32, null, new byte[8192], 512);
        var cache = new BrimDeck.LruCache<(int Text, double Scale), BitmapSource>(512, 1024 * 1024);
        for (int i = 0; i < 256; i++) cache.Add((i, 1.25), image, 8192);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 256; i < 1280; i++) cache.Add((i, 1.25), image, 8192);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"Raster cache allocated {allocated} B for 1024 evictions");
        bool bounded = cache.Count == 128 && cache.Bytes == 1024 * 1024
            && !cache.TryGetValue((1151, 1.25), out _) && cache.TryGetValue((1152, 1.25), out var kept) && kept == image;
        cache.Clear();
        var small = new BrimDeck.LruCache<int, string>(3, 12);
        small.Add(1, "A", 2); small.Add(2, "B", 2); small.Add(3, "C", 2);
        small.TryGetValue(1, out _);
        small.Add(4, "D", 2); // count limit evicts 2
        small.Add(4, "updated", 3);
        bool recent = !small.TryGetValue(2, out _) && small.Count == 3 && small.Bytes == 7
            && small.TryGetValue(4, out var updated) && updated == "updated";
        small.Add(4, "new", 11); // replacing 4 also evicts 3 and 1
        small.Add(4, "oversize", 13);
        check("Raster cache reuses evicted nodes within count and byte limits",
            bounded && allocated == 0 && cache.Count == 0 && cache.Bytes == 0 && recent
            && small.Count == 1 && small.Bytes == 11 && small.TryGetValue(4, out var value) && value == "new");
    }

    private static byte[] Encode(BitmapEncoder encoder, BitmapSource image)
    {
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }
}
