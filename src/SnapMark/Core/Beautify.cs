using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace SnapMark.Core;

/// <summary>"Beautify" frame: gradient background, padding, rounded corners and a soft shadow around the capture.</summary>
public static class Beautify
{
    public static readonly (string Name, Color From, Color To)[] Presets =
    {
        ("Ocean", Color.FromRgb(0x4F, 0x8B, 0xFF), Color.FromRgb(0x9B, 0x5C, 0xF6)),
        ("Sunset", Color.FromRgb(0xFF, 0x9A, 0x5A), Color.FromRgb(0xFF, 0x3D, 0x7F)),
        ("Mint", Color.FromRgb(0x34, 0xD3, 0x99), Color.FromRgb(0x0E, 0xA5, 0xE9)),
        ("Lavender", Color.FromRgb(0xC4, 0xB5, 0xFD), Color.FromRgb(0xF0, 0xAB, 0xFC)),
        ("Graphite", Color.FromRgb(0x3F, 0x3F, 0x46), Color.FromRgb(0x18, 0x18, 0x1B)),
        ("Snow", Color.FromRgb(0xF8, 0xFA, 0xFC), Color.FromRgb(0xE2, 0xE8, 0xF0)),
        ("Peach", Color.FromRgb(0xFF, 0xD3, 0xA5), Color.FromRgb(0xFD, 0x6F, 0x8E)),
        ("Aurora", Color.FromRgb(0x00, 0xC9, 0xA7), Color.FromRgb(0x84, 0x5E, 0xC2)),
        ("Citrus", Color.FromRgb(0xFD, 0xE0, 0x47), Color.FromRgb(0xF9, 0x73, 0x16)),
        ("Lagoon", Color.FromRgb(0x22, 0xD3, 0xEE), Color.FromRgb(0x1D, 0x4E, 0xD8)),
        ("Berry", Color.FromRgb(0xEC, 0x48, 0x99), Color.FromRgb(0x7C, 0x3A, 0xED)),
        ("Forest", Color.FromRgb(0x84, 0xCC, 0x16), Color.FromRgb(0x15, 0x80, 0x3D)),
        ("Midnight", Color.FromRgb(0x1E, 0x3A, 0x8A), Color.FromRgb(0x0F, 0x17, 0x2A)),
        ("Rose Gold", Color.FromRgb(0xF4, 0xC4, 0xB0), Color.FromRgb(0xB7, 0x6E, 0x79)),
        ("Sky", Color.FromRgb(0xE0, 0xF2, 0xFE), Color.FromRgb(0x7D, 0xD3, 0xFC)),
        ("Flamingo", Color.FromRgb(0xFB, 0x71, 0x85), Color.FromRgb(0xFD, 0xBA, 0x74)),
        ("Nebula", Color.FromRgb(0x6D, 0x28, 0xD9), Color.FromRgb(0xDB, 0x27, 0x77)),
        ("Sand", Color.FromRgb(0xFE, 0xF3, 0xC7), Color.FromRgb(0xD6, 0xB4, 0x8A)),
        ("Ice", Color.FromRgb(0xA5, 0xF3, 0xFC), Color.FromRgb(0xC4, 0xB5, 0xFD)),
        ("Ember", Color.FromRgb(0xF9, 0x73, 0x16), Color.FromRgb(0x7F, 0x1D, 0x1D)),
        ("Cotton Candy", Color.FromRgb(0xFB, 0xC2, 0xEB), Color.FromRgb(0xA6, 0xC1, 0xEE)),
        ("Mango", Color.FromRgb(0xFF, 0xE2, 0x9F), Color.FromRgb(0xFF, 0x71, 0x9A)),
        ("Emerald Night", Color.FromRgb(0x10, 0xB9, 0x81), Color.FromRgb(0x06, 0x2F, 0x2B)),
        ("Steel", Color.FromRgb(0xCB, 0xD5, 0xE1), Color.FromRgb(0x47, 0x55, 0x69)),
    };

    // ───────────────────────────── Best match for an image ─────────────────────────────

    /// <summary>
    /// Presets ordered from the one that stands out best against the image. Compared in CIELAB (perceptual) with the
    /// colour of the image's outer band (what touches the frame): lightness separation from both ends of the gradient
    /// counts most (so neither end blends in); neutral images (screenshots) favour colourful frames, colourful photos
    /// favour an opposite hue; gradients with a very wide light→dark span get a small penalty.
    /// </summary>
    public static int[] Ranked(BitmapSource image)
    {
        var im = EdgeColour(image);
        double ic = Math.Sqrt(im.A * im.A + im.B * im.B);
        double Score(int i)
        {
            var f = ToLab(Presets[i].From);
            var t = ToLab(Presets[i].To);
            double D((double L, double A, double B) c)
            {
                double dl = c.L - im.L, da = (c.A - im.A) * 0.45, db = (c.B - im.B) * 0.45;
                return Math.Sqrt(dl * dl + da * da + db * db);
            }
            double sep = Math.Min(D(f), D(t)) / 100;
            double pa = (f.A + t.A) / 2, pb = (f.B + t.B) / 2, pc = Math.Sqrt(pa * pa + pb * pb);
            double hue = ic > 8 && pc > 10 ? Math.Abs(Math.IEEERemainder(Math.Atan2(im.B, im.A) - Math.Atan2(pb, pa), 2 * Math.PI)) / Math.PI : 0;
            double colour = ic <= 8 ? 0.18 * Math.Min(1, pc / 40) : 0.22 * hue * Math.Min(1, pc / 25);
            double span = Math.Abs(f.L - t.L) / 100 * 0.1;
            return sep + colour - span;
        }
        return Enumerable.Range(0, Presets.Length).OrderByDescending(Score).ToArray();
    }

    public static int BestFor(BitmapSource image) => Ranked(image)[0];

    /// <summary>Average Lab colour of the outer 15% band of the image (sampled on a small copy).</summary>
    private static (double L, double A, double B) EdgeColour(BitmapSource image)
    {
        const int S = 64;
        var small = new FormatConvertedBitmap(new TransformedBitmap(image, new ScaleTransform(S / (double)image.PixelWidth, S / (double)image.PixelHeight)), PixelFormats.Bgra32, null, 0);
        int w = small.PixelWidth, h = small.PixelHeight;
        var px = new byte[w * h * 4];
        small.CopyPixels(px, w * 4, 0);
        int band = Math.Max(1, (int)(Math.Min(w, h) * 0.15));
        double L = 0, A = 0, B = 0, n = 0;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            if (x >= band && x < w - band && y >= band && y < h - band) continue;
            int o = (y * w + x) * 4;
            if (px[o + 3] < 128) continue; // transparent (cut-out): doesn't count
            var (l, a, b) = ToLab(Color.FromRgb(px[o + 2], px[o + 1], px[o]));
            L += l; A += a; B += b; n++;
        }
        if (n == 0) return (50, 0, 0);
        return (L / n, A / n, B / n);
    }

    private static (double L, double A, double B) ToLab(Color c)
    {
        static double Lin(byte v) { double s = v / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        double r = Lin(c.R), g = Lin(c.G), b = Lin(c.B);
        double x = (0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.95047, y = 0.2126 * r + 0.7152 * g + 0.0722 * b, z = (0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.08883;
        static double F(double t) => t > 0.008856 ? Math.Cbrt(t) : 7.787 * t + 16.0 / 116;
        double fx = F(x), fy = F(y), fz = F(z);
        return (116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz));
    }

    public static Brush MakeBrush(int preset)
    {
        var p = Presets[Math.Clamp(preset, 0, Presets.Length - 1)];
        var b = new LinearGradientBrush(p.From, p.To, new Point(0, 0), new Point(1, 1));
        b.Freeze();
        return b;
    }

    public static DropShadowEffect MakeShadow() => new() { BlurRadius = 40, ShadowDepth = 10, Direction = 270, Opacity = 0.45, Color = Colors.Black };

    /// <summary>Composes the final framed image at 1:1 pixel scale.</summary>
    public static BitmapSource Compose(BitmapSource flat, AppSettings s)
    {
        int w = flat.PixelWidth, h = flat.PixelHeight;
        double pad = Math.Max(0, Math.Round(s.BeautyPadding)), r = Math.Max(0, s.BeautyRadius);

        bool cutout = ImageTools.HasTransparency(flat);
        var inner = new Grid { Width = w, Height = h };
        if (s.BeautyShadow && !cutout)
            inner.Children.Add(new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(r), Effect = MakeShadow() });
        var img = new Image { Source = flat, Width = w, Height = h, Stretch = Stretch.Fill };
        if (r > 0) img.Clip = new RectangleGeometry(new Rect(0, 0, w, h), r, r);
        // For cut-out subjects the shadow follows their outline (effect on a wrapper so the clip doesn't cut it).
        inner.Children.Add(s.BeautyShadow && cutout ? new Grid { Effect = MakeShadow(), Children = { img } } : img);

        var frame = new Border { Padding = new Thickness(pad), Background = MakeBrush(s.BeautyBackground), Child = inner };
        int W = w + (int)(pad * 2), H = h + (int)(pad * 2);
        frame.Measure(new Size(W, H));
        frame.Arrange(new Rect(0, 0, W, H));
        frame.UpdateLayout();

        var rtb = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(frame);
        rtb.Freeze();
        return rtb;
    }
}
