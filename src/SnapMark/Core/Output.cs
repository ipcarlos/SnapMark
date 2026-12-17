using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace SnapMark.Core;

/// <summary>Clipboard, file saving and OCR shared by the editor, quick card and pinned windows.</summary>
public static class Output
{
    /// <param name="extra">An additional private format stored next to the image.</param>
    public static bool CopyImage(BitmapSource bmp, (string Format, byte[] Data)? extra = null)
    {
        var data = new DataObject();
        // Classic bitmap for every app (transparent areas become white); PNG keeps the transparency for apps that read it.
        var bgr = new FormatConvertedBitmap(FlattenOnWhite(bmp), PixelFormats.Bgr32, null, 0);
        bgr.Freeze();
        data.SetImage(bgr);
        data.SetData("PNG", EncodePng(bmp));
        if (extra is { } x) data.SetData(x.Format, new MemoryStream(x.Data));
        return SetClipboard(data);
    }

    public static bool CopyText(string text)
    {
        var data = new DataObject();
        data.SetText(text, TextDataFormat.UnicodeText);
        return SetClipboard(data);
    }

    private static bool SetClipboard(DataObject data)
    {
        for (int i = 0; i < 8; i++)
        {
            try
            {
                Clipboard.SetDataObject(data, true);
                return true;
            }
            catch (COMException)
            {
                Thread.Sleep(60);
            }
        }
        return false;
    }

    /// <summary>Composites transparent images on white (for JPG and classic clipboard bitmaps).</summary>
    public static BitmapSource FlattenOnWhite(BitmapSource bmp)
    {
        if (!ImageTools.HasTransparency(bmp)) return bmp;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var r = new Rect(0, 0, bmp.PixelWidth, bmp.PixelHeight);
            dc.DrawRectangle(Brushes.White, null, r);
            dc.DrawImage(bmp, r);
        }
        var rtb = new RenderTargetBitmap(bmp.PixelWidth, bmp.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    public static MemoryStream EncodePng(BitmapSource bmp)
    {
        var ms = new MemoryStream();
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        enc.Save(ms);
        ms.Position = 0;
        return ms;
    }

    /// <summary>Shows a Save dialog and writes PNG or JPG. Returns the file name, or null if cancelled.</summary>
    public static string? SaveWithDialog(Window? owner, BitmapSource bmp, string? suggestedName = null)
    {
        var settings = App.Settings;
        var dlg = new SaveFileDialog
        {
            Title = Tr.SaveCapture,
            Filter = Tr.Spanish ? "Imagen PNG (*.png)|*.png|Imagen JPEG (*.jpg)|*.jpg;*.jpeg" : "PNG image (*.png)|*.png|JPEG image (*.jpg)|*.jpg;*.jpeg",
            FileName = (string.IsNullOrWhiteSpace(suggestedName) ? $"SnapMark_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}" : suggestedName) + ".png",
            DefaultExt = ".png",
            AddExtension = true,
            InitialDirectory = Directory.Exists(settings.LastSaveFolder)
                ? settings.LastSaveFolder
                : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dlg.ShowDialog(owner) != true) return null;

        try
        {
            string ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
            BitmapEncoder enc;
            if (ext is ".jpg" or ".jpeg")
            {
                enc = new JpegBitmapEncoder { QualityLevel = 92 };
                enc.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(FlattenOnWhite(bmp), PixelFormats.Bgr32, null, 0)));
            }
            else
            {
                enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
            }
            using (var fs = File.Create(dlg.FileName)) enc.Save(fs);
            settings.LastSaveFolder = Path.GetDirectoryName(dlg.FileName);
            settings.Save();
            return dlg.FileName;
        }
        catch (Exception ex)
        {
            MessageBox.Show((Tr.Spanish ? "No se pudo guardar la imagen:\n" : "Could not save the image:\n") + ex.Message, "SnapMark", MessageBoxButton.OK, MessageBoxImage.Error);
            return null;
        }
    }

    /// <summary>Offline text recognition with the OCR engine built into Windows (user profile languages).</summary>
    public static async Task<string?> RecognizeTextAsync(BitmapSource bmp)
    {
        var engine = Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine == null) return null;

        // Small text is recognised much better when upscaled.
        BitmapSource src = bmp;
        uint max = Windows.Media.Ocr.OcrEngine.MaxImageDimension;
        double scale = Math.Min(2.0, max / (double)Math.Max(bmp.PixelWidth, bmp.PixelHeight));
        if (Math.Max(bmp.PixelWidth, bmp.PixelHeight) < 1600 && scale > 1.01)
        {
            var t = new TransformedBitmap(bmp, new ScaleTransform(scale, scale));
            t.Freeze();
            src = t;
        }
        else if (scale < 1)
        {
            var t = new TransformedBitmap(bmp, new ScaleTransform(scale, scale));
            t.Freeze();
            src = t;
        }

        using var png = EncodePng(src);
        using var ras = png.AsRandomAccessStream();
        var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(ras);
        using var soft = await decoder.GetSoftwareBitmapAsync(
            Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied);
        var result = await engine.RecognizeAsync(soft);

        var sb = new StringBuilder();
        foreach (var line in result.Lines) sb.AppendLine(line.Text);
        return sb.ToString().TrimEnd();
    }
}
