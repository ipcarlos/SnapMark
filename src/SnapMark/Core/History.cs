using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnapMark.Editor;

namespace SnapMark.Core;

public sealed class HistoryEntry
{
    public string Folder { get; init; } = "";
    public DateTime Time { get; init; }
    public string ImagePath => Path.Combine(Folder, "capture.png");
    public string ThumbPath => Path.Combine(Folder, "thumb.png");
    public string MetaPath => Path.Combine(Folder, "meta.json");
}

/// <summary>Recent captures on disk (%LocalAppData%\SnapMark\History), with their editable annotations.</summary>
public static class HistoryStore
{
    public const int MaxEntries = 30;
    private const double ThumbWidth = 240;

    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapMark", "History");

    public static HistoryEntry? Create(BitmapSource image, Int32Rect screenRect)
    {
        if (!App.Settings.KeepHistory) return null;
        try
        {
            var now = DateTime.Now;
            var folder = Path.Combine(Root, now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(folder);
            var entry = new HistoryEntry { Folder = folder, Time = now };
            var meta = new HistoryMeta { ScreenX = screenRect.X, ScreenY = screenRect.Y };
            var thumb = MakeThumb(image);
            Task.Run(() =>
            {
                try
                {
                    WritePng(image, entry.ImagePath);
                    WritePng(thumb, entry.ThumbPath);
                    File.WriteAllText(entry.MetaPath, JsonSerializer.Serialize(meta));
                    Prune();
                }
                catch { /* history is best effort */ }
            });
            return entry;
        }
        catch
        {
            return null;
        }
    }

    /// <param name="newBase">The (cropped) base image when it changed in the editor, so annotations still line up.</param>
    public static void SaveAnnotations(HistoryEntry entry, IEnumerable<Annotation> items, BitmapSource flattened, BitmapSource? newBase = null)
    {
        try
        {
            if (!Directory.Exists(entry.Folder)) return;
            var meta = ReadMeta(entry) ?? new HistoryMeta();
            meta.Annotations = items.Select(AnnotationDto.From).ToList();
            var thumb = MakeThumb(flattened);
            var json = JsonSerializer.Serialize(meta);
            Task.Run(() =>
            {
                try
                {
                    if (newBase != null) WritePng(newBase, entry.ImagePath);
                    File.WriteAllText(entry.MetaPath, json);
                    WritePng(thumb, entry.ThumbPath);
                }
                catch { }
            });
        }
        catch { }
    }

    public static List<HistoryEntry> List()
    {
        if (!Directory.Exists(Root)) return new List<HistoryEntry>();
        return Directory.GetDirectories(Root)
            .Select(d => new HistoryEntry
            {
                Folder = d,
                Time = DateTime.TryParseExact(Path.GetFileName(d), "yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)
                    ? t : Directory.GetCreationTime(d),
            })
            .Where(e => File.Exists(e.ImagePath))
            .OrderByDescending(e => e.Time)
            .ToList();
    }

    public static (BitmapSource Image, List<Annotation> Annotations, Int32Rect? ScreenRect)? Load(HistoryEntry entry)
    {
        try
        {
            var img = LoadBitmap(entry.ImagePath, 0);
            var meta = ReadMeta(entry);
            var items = meta?.Annotations?.Select(d => d.ToAnnotation()).ToList() ?? new List<Annotation>();
            Int32Rect? rect = meta == null ? null : new Int32Rect(meta.ScreenX, meta.ScreenY, img.PixelWidth, img.PixelHeight);
            return (img, items, rect);
        }
        catch
        {
            return null;
        }
    }

    public static void Delete(HistoryEntry entry)
    {
        try { Directory.Delete(entry.Folder, true); } catch { }
    }

    public static void Clear()
    {
        try { if (Directory.Exists(Root)) Directory.Delete(Root, true); } catch { }
    }

    public static BitmapSource LoadBitmap(string path, int decodeWidth)
    {
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad; // do not lock the file
        bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        if (decodeWidth > 0) bi.DecodePixelWidth = decodeWidth;
        bi.UriSource = new Uri(path);
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    private static void Prune()
    {
        foreach (var old in List().Skip(MaxEntries)) Delete(old);
    }

    private static HistoryMeta? ReadMeta(HistoryEntry entry)
    {
        try { return File.Exists(entry.MetaPath) ? JsonSerializer.Deserialize<HistoryMeta>(File.ReadAllText(entry.MetaPath)) : null; }
        catch { return null; }
    }

    private static BitmapSource MakeThumb(BitmapSource img)
    {
        double s = Math.Min(1, ThumbWidth / img.PixelWidth);
        BitmapSource t = s < 1 ? new TransformedBitmap(img, new ScaleTransform(s, s)) : img;
        // Materialise so it can be encoded on a worker thread.
        var wb = new WriteableBitmap(t);
        wb.Freeze();
        return wb;
    }

    private static void WritePng(BitmapSource bmp, string path)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}

public sealed class HistoryMeta
{
    public int ScreenX { get; set; }
    public int ScreenY { get; set; }
    public List<AnnotationDto>? Annotations { get; set; }
}

/// <summary>Plain serialisable form of <see cref="Annotation"/>.</summary>
public sealed class AnnotationDto
{
    public string Kind { get; set; } = "";
    public string Color { get; set; } = "#FFFF0000";
    public double Stroke { get; set; }
    public double[] P { get; set; } = Array.Empty<double>();   // P1x,P1y,P2x,P2y,Cx,Cy
    public double[] B { get; set; } = Array.Empty<double>();   // x,y,w,h
    public double Angle { get; set; }
    public double[] Pts { get; set; } = Array.Empty<double>(); // pen points, flattened
    public string Text { get; set; } = "";
    public double FontSize { get; set; }
    public int Number { get; set; }
    public double Strength { get; set; }
    public double Ow { get; set; }                         // outline width
    public string Oc { get; set; } = "#FFFFFFFF";           // outline colour

    public static AnnotationDto From(Annotation a) => new()
    {
        Kind = a.Kind.ToString(),
        Color = a.Color.ToString(CultureInfo.InvariantCulture),
        Stroke = a.Stroke,
        P = new[] { a.P1.X, a.P1.Y, a.P2.X, a.P2.Y, a.C.X, a.C.Y },
        B = new[] { a.Bounds.X, a.Bounds.Y, a.Bounds.Width, a.Bounds.Height },
        Angle = a.Angle,
        Pts = a.Points.SelectMany(p => new[] { p.X, p.Y }).ToArray(),
        Text = a.Text,
        FontSize = a.FontSize,
        Number = a.Number,
        Strength = a.Strength,
        Ow = a.OutlineWidth,
        Oc = a.OutlineColor.ToString(CultureInfo.InvariantCulture),
    };

    public Annotation ToAnnotation()
    {
        var a = new Annotation
        {
            Kind = Enum.TryParse<ToolKind>(Kind, out var k) ? k : ToolKind.Rectangle,
            Color = (System.Windows.Media.Color)ColorConverter.ConvertFromString(Color),
            Stroke = Stroke,
            Angle = Angle,
            Text = Text,
            FontSize = FontSize,
            Number = Number,
            Strength = Strength,
            OutlineWidth = Ow,
            OutlineColor = (System.Windows.Media.Color)ColorConverter.ConvertFromString(string.IsNullOrEmpty(Oc) ? "#FFFFFFFF" : Oc),
        };
        if (P.Length == 6) { a.P1 = new Point(P[0], P[1]); a.P2 = new Point(P[2], P[3]); a.C = new Point(P[4], P[5]); }
        if (B.Length == 4) a.Bounds = new Rect(B[0], B[1], Math.Max(0, B[2]), Math.Max(0, B[3]));
        for (int i = 0; i + 1 < Pts.Length; i += 2) a.Points.Add(new Point(Pts[i], Pts[i + 1]));
        return a;
    }
}
