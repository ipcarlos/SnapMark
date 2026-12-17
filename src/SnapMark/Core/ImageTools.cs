using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using DrawingImaging = System.Drawing.Imaging;

namespace SnapMark.Core;

public static class ImageTools
{
    /// <summary>Captures every monitor. Returns the bitmap and the virtual-screen rect in physical pixels.</summary>
    public static (BitmapSource Image, Int32Rect Bounds) CaptureVirtualScreen()
    {
        int x = Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN);
        int y = Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN);
        int w = Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN);
        int h = Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN);

        using var bmp = new Drawing.Bitmap(w, h, DrawingImaging.PixelFormat.Format32bppRgb);
        using (var g = Drawing.Graphics.FromImage(bmp))
            g.CopyFromScreen(x, y, 0, 0, new Drawing.Size(w, h), Drawing.CopyPixelOperation.SourceCopy);

        var data = bmp.LockBits(new Drawing.Rectangle(0, 0, w, h), DrawingImaging.ImageLockMode.ReadOnly, DrawingImaging.PixelFormat.Format32bppRgb);
        try
        {
            var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, data.Scan0, data.Stride * h, data.Stride);
            src.Freeze();
            return (src, new Int32Rect(x, y, w, h));
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    public static BitmapSource Crop(BitmapSource src, Int32Rect r)
    {
        // Keep transparency for images that have it (opened PNGs, removed backgrounds).
        var fmt = src.Format == PixelFormats.Bgra32 || src.Format == PixelFormats.Pbgra32 ? src.Format : PixelFormats.Bgr32;
        if (src.Format != fmt) src = new FormatConvertedBitmap(src, fmt, null, 0);
        int stride = r.Width * 4;
        var buf = new byte[stride * r.Height];
        src.CopyPixels(r, buf, stride, 0);
        var res = BitmapSource.Create(r.Width, r.Height, 96, 96, fmt, null, buf, stride);
        res.Freeze();
        return res;
    }

    public static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".ico", ".jfif", ".heic" };

    public static bool IsImageFile(string path) =>
        Array.IndexOf(ImageExtensions, System.IO.Path.GetExtension(path).ToLowerInvariant()) >= 0;

    /// <summary>Loads an image file at 96 dpi, 32 bpp (keeps transparency), without locking the file.</summary>
    public static BitmapSource LoadFile(string path)
    {
        using var fs = System.IO.File.OpenRead(path);
        return Normalize(BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0]);
    }

    /// <summary>PNG data from the clipboard or a drop, decoded in memory.</summary>
    public static BitmapSource LoadPng(System.IO.Stream png) =>
        Normalize(BitmapDecoder.Create(png, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0]);

    /// <summary>Image on the clipboard: PNG data (keeps alpha), copied image files, or a plain bitmap.</summary>
    public static BitmapSource? FromClipboard()
    {
        try
        {
            if (Clipboard.ContainsData("PNG") && Clipboard.GetData("PNG") is System.IO.Stream png)
                return LoadPng(png);
            if (Clipboard.ContainsFileDropList())
                foreach (var f in Clipboard.GetFileDropList())
                    if (f != null && IsImageFile(f)) return LoadFile(f);
            if (Clipboard.ContainsImage() && Clipboard.GetImage() is BitmapSource bmp)
            {
                // Plain DIBs often carry a garbage alpha channel: ignore it.
                var opaque = new FormatConvertedBitmap(bmp, PixelFormats.Bgr32, null, 0);
                return Normalize(opaque);
            }
        }
        catch { /* clipboard busy or unsupported data */ }
        return null;
    }

    public static bool ClipboardHasImage()
    {
        try { return Clipboard.ContainsImage() || Clipboard.ContainsData("PNG") || (Clipboard.ContainsFileDropList() && Clipboard.GetFileDropList().Cast<string>().Any(IsImageFile)); }
        catch { return false; }
    }

    private static BitmapSource Normalize(BitmapSource src)
    {
        bool alpha = src.Format == PixelFormats.Bgra32 || src.Format == PixelFormats.Pbgra32 || src.Format == PixelFormats.Prgba64
                     || src.Format == PixelFormats.Rgba64 || src.Format == PixelFormats.Rgba128Float || src.Format == PixelFormats.Prgba128Float
                     || src.Palette?.Colors.Any(c => c.A < 255) == true;
        var fmt = alpha ? PixelFormats.Bgra32 : PixelFormats.Bgr32;
        BitmapSource conv = src.Format == fmt ? src : new FormatConvertedBitmap(src, fmt, null, 0);
        int w = conv.PixelWidth, h = conv.PixelHeight;
        var px = new byte[w * h * 4];
        conv.CopyPixels(px, w * 4, 0);
        var res = BitmapSource.Create(w, h, 96, 96, fmt, null, px, w * 4);
        res.Freeze();
        return res;
    }

    /// <summary>True when the image has any pixel that is not fully opaque.</summary>
    public static bool HasTransparency(BitmapSource src)
    {
        if (src.Format != PixelFormats.Bgra32 && src.Format != PixelFormats.Pbgra32) return false;
        int w = src.PixelWidth, h = src.PixelHeight;
        var px = new byte[w * h * 4];
        src.CopyPixels(px, w * 4, 0);
        for (int i = 3; i < px.Length; i += 4) if (px[i] < 255) return true;
        return false;
    }

    private static (byte[] Px, int W, int H) Pixels(BitmapSource src)
    {
        var conv = new FormatConvertedBitmap(src, PixelFormats.Bgr32, null, 0);
        int w = conv.PixelWidth, h = conv.PixelHeight;
        var px = new byte[w * h * 4];
        conv.CopyPixels(px, w * 4, 0);
        return (px, w, h);
    }

    private static BitmapSource FromPixels(byte[] px, int w, int h)
    {
        var res = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
        res.Freeze();
        return res;
    }

    /// <summary>Gaussian-like blur (3 passes of separable box blur, edges clamped).</summary>
    public static BitmapSource Blur(BitmapSource src, int radius)
    {
        var (a, w, h) = Pixels(src);
        var b = new byte[a.Length];
        for (int i = 0; i < 3; i++)
        {
            BoxH(a, b, w, h, radius);
            BoxV(b, a, w, h, radius);
        }
        return FromPixels(a, w, h);
    }

    private static void BoxH(byte[] s, byte[] d, int w, int h, int r)
    {
        int div = 2 * r + 1;
        for (int y = 0; y < h; y++)
        {
            int row = y * w * 4;
            int sb = 0, sg = 0, sr = 0;
            for (int i = -r; i <= r; i++)
            {
                int idx = row + Math.Clamp(i, 0, w - 1) * 4;
                sb += s[idx]; sg += s[idx + 1]; sr += s[idx + 2];
            }
            for (int x = 0; x < w; x++)
            {
                int o = row + x * 4;
                d[o] = (byte)(sb / div); d[o + 1] = (byte)(sg / div); d[o + 2] = (byte)(sr / div); d[o + 3] = 255;
                int add = row + Math.Min(x + r + 1, w - 1) * 4;
                int rem = row + Math.Max(x - r, 0) * 4;
                sb += s[add] - s[rem]; sg += s[add + 1] - s[rem + 1]; sr += s[add + 2] - s[rem + 2];
            }
        }
    }

    private static void BoxV(byte[] s, byte[] d, int w, int h, int r)
    {
        int div = 2 * r + 1, stride = w * 4;
        for (int x = 0; x < w; x++)
        {
            int col = x * 4;
            int sb = 0, sg = 0, sr = 0;
            for (int i = -r; i <= r; i++)
            {
                int idx = Math.Clamp(i, 0, h - 1) * stride + col;
                sb += s[idx]; sg += s[idx + 1]; sr += s[idx + 2];
            }
            for (int y = 0; y < h; y++)
            {
                int o = y * stride + col;
                d[o] = (byte)(sb / div); d[o + 1] = (byte)(sg / div); d[o + 2] = (byte)(sr / div); d[o + 3] = 255;
                int add = Math.Min(y + r + 1, h - 1) * stride + col;
                int rem = Math.Max(y - r, 0) * stride + col;
                sb += s[add] - s[rem]; sg += s[add + 1] - s[rem + 1]; sr += s[add + 2] - s[rem + 2];
            }
        }
    }

    /// <summary>Mosaic: every block x block cell gets its average colour.</summary>
    public static BitmapSource Pixelate(BitmapSource src, int block)
    {
        var (p, w, h) = Pixels(src);
        int stride = w * 4;
        for (int by = 0; by < h; by += block)
        for (int bx = 0; bx < w; bx += block)
        {
            int ex = Math.Min(bx + block, w), ey = Math.Min(by + block, h);
            long sb = 0, sg = 0, sr = 0; int n = 0;
            for (int y = by; y < ey; y++)
            for (int x = bx; x < ex; x++)
            {
                int o = y * stride + x * 4;
                sb += p[o]; sg += p[o + 1]; sr += p[o + 2]; n++;
            }
            byte b = (byte)(sb / n), g = (byte)(sg / n), rr = (byte)(sr / n);
            for (int y = by; y < ey; y++)
            for (int x = bx; x < ex; x++)
            {
                int o = y * stride + x * 4;
                p[o] = b; p[o + 1] = g; p[o + 2] = rr; p[o + 3] = 255;
            }
        }
        return FromPixels(p, w, h);
    }
}
