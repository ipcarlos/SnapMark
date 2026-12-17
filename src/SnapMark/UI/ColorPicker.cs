using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SnapMark.UI;

/// <summary>Compact colour picker: preset swatches, saturation/value square, hue bar and hex input.</summary>
public sealed class ColorPicker : Border
{
    private const double W = 220, SvH = 132, HueH = 12;

    private static readonly string[] Presets =
    {
        "#EF4444", "#F97316", "#FACC15", "#22C55E", "#14B8A6", "#06B6D4", "#3B82F6", "#6366F1",
        "#A855F7", "#EC4899", "#FFFFFF", "#9CA3AF", "#4B5563", "#000000",
    };

    private readonly Rectangle _svBase;
    private readonly Canvas _sv;
    private readonly Ellipse _svThumb;
    private readonly Canvas _hue;
    private readonly Border _hueThumb;
    private readonly TextBox _hex;
    private readonly Border _preview;
    private double _h, _s = 1, _v = 1;
    private bool _syncing;

    public Color Color { get; private set; } = Colors.Red;
    public event Action<Color>? ColorChanged;
    /// <summary>The colour under the pointer, to show it before it is chosen; null = back to the real one.</summary>
    public event Action<Color?>? ColorPreview;

    public ColorPicker()
    {
        var root = new StackPanel { Width = W };

        var presets = new WrapPanel { Margin = new Thickness(-2, -2, -2, 10) };
        foreach (var hex in Presets)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            var sw = new Border
            {
                Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Margin = new Thickness(3),
                Background = new SolidColorBrush(c), BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 255, 255, 255)),
                BorderThickness = new Thickness(1), Cursor = Cursors.Hand, ToolTip = hex,
            };
            sw.MouseEnter += (_, _) => Preview(c);
            sw.MouseLeave += (_, _) => Preview(null);
            sw.MouseLeftButtonUp += (_, _) => SetColor(c, true);
            presets.Children.Add(sw);
        }
        root.Children.Add(presets);

        // Saturation / value square
        _sv = new Canvas { Width = W, Height = SvH, Background = Brushes.Transparent, ClipToBounds = true, Cursor = Cursors.Cross };
        _svBase = new Rectangle { Width = W, Height = SvH, RadiusX = 6, RadiusY = 6 };
        _sv.Children.Add(_svBase);
        _sv.Children.Add(new Rectangle { Width = W, Height = SvH, RadiusX = 6, RadiusY = 6, Fill = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) });
        _sv.Children.Add(new Rectangle { Width = W, Height = SvH, RadiusX = 6, RadiusY = 6, Fill = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) });
        _svThumb = new Ellipse { Width = 14, Height = 14, Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
        _sv.Children.Add(_svThumb);
        HookDrag(_sv, p =>
        {
            (_s, _v) = SvAt(p);
            Commit();
        }, p => { var (s, v) = SvAt(p); return FromHsv(_h, s, v); });
        root.Children.Add(_sv);

        // Hue bar
        _hue = new Canvas { Width = W, Height = HueH + 6, Margin = new Thickness(0, 10, 0, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand };
        var hueStops = new GradientStopCollection();
        string[] hues = { "#FF0000", "#FFFF00", "#00FF00", "#00FFFF", "#0000FF", "#FF00FF", "#FF0000" };
        for (int i = 0; i < hues.Length; i++) hueStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(hues[i]), i / 6.0));
        var hueRect = new Rectangle { Width = W, Height = HueH, RadiusX = 6, RadiusY = 6, Fill = new LinearGradientBrush(hueStops, 0) };
        Canvas.SetTop(hueRect, 3);
        _hue.Children.Add(hueRect);
        _hueThumb = new Border { Width = 8, Height = HueH + 6, CornerRadius = new CornerRadius(3), BorderBrush = Brushes.White, BorderThickness = new Thickness(2), IsHitTestVisible = false };
        _hue.Children.Add(_hueThumb);
        HookDrag(_hue, p =>
        {
            _h = HueAt(p);
            Commit();
        }, p => FromHsv(HueAt(p), _s, _v));
        root.Children.Add(_hue);

        // Hex row
        var row = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        _preview = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(6), BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 255, 255, 255)), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 0) };
        DockPanel.SetDock(_preview, Dock.Left);
        row.Children.Add(_preview);
        _hex = new TextBox { Style = (Style)Application.Current.FindResource("FieldBox"), Height = 28, FontFamily = new FontFamily("Consolas"), FontSize = 13 };
        _hex.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ParseHex(); e.Handled = true; } };
        _hex.LostKeyboardFocus += (_, _) => ParseHex();
        row.Children.Add(_hex);
        root.Children.Add(row);

        Child = root;
        SetColor(Colors.Red, false);
    }

    private static (double S, double V) SvAt(Point p) => (Math.Clamp(p.X / W, 0, 1), 1 - Math.Clamp(p.Y / SvH, 0, 1));
    private static double HueAt(Point p) => Math.Clamp(p.X / W, 0, 0.9999) * 360;

    private void Preview(Color? c)
    {
        _preview.Background = new SolidColorBrush(c ?? Color);
        ColorPreview?.Invoke(c);
    }

    /// <param name="colorAt">The colour a click at that point would choose (previewed while hovering).</param>
    private void HookDrag(Canvas target, Action<Point> update, Func<Point, Color> colorAt)
    {
        target.MouseLeftButtonDown += (_, e) => { target.CaptureMouse(); update(e.GetPosition(target)); e.Handled = true; };
        target.MouseMove += (_, e) => { if (target.IsMouseCaptured) update(e.GetPosition(target)); else Preview(colorAt(e.GetPosition(target))); };
        target.MouseLeave += (_, _) => Preview(null);
        target.MouseLeftButtonUp += (_, _) => target.ReleaseMouseCapture();
    }

    private void ParseHex()
    {
        if (_syncing) return;
        var t = _hex.Text.Trim().TrimStart('#');
        if (t.Length == 3) t = string.Concat(t[0], t[0], t[1], t[1], t[2], t[2]);
        if (t.Length == 6 && int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v))
            SetColor(Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v), true);
        else
            UpdateVisuals();
    }

    public void SetColor(Color c, bool raise)
    {
        var (h, s, v) = ToHsv(c);
        if (s > 0.001 && v > 0.001) _h = h;
        _s = s; _v = v;
        Color = Color.FromRgb(c.R, c.G, c.B);
        UpdateVisuals();
        if (raise) RaiseChanged();
    }

    private void Commit()
    {
        Color = FromHsv(_h, _s, _v);
        UpdateVisuals();
        RaiseChanged();
    }

    private void RaiseChanged()
    {
        ColorPreview?.Invoke(null); // the chosen colour replaces the preview
        ColorChanged?.Invoke(Color);
    }

    private void UpdateVisuals()
    {
        _syncing = true;
        _svBase.Fill = new SolidColorBrush(FromHsv(_h, 1, 1));
        Canvas.SetLeft(_svThumb, _s * W - 7);
        Canvas.SetTop(_svThumb, (1 - _v) * SvH - 7);
        _svThumb.Stroke = _v > 0.55 && _s < 0.4 ? Brushes.Black : Brushes.White;
        Canvas.SetLeft(_hueThumb, _h / 360 * W - 4);
        _preview.Background = new SolidColorBrush(Color);
        _hex.Text = $"#{Color.R:X2}{Color.G:X2}{Color.B:X2}";
        _syncing = false;
    }

    public static (double H, double S, double V) ToHsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = 0;
        if (d > 0)
        {
            if (max == r) h = 60 * (((g - b) / d) % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
        }
        if (h < 0) h += 360;
        return (h, max == 0 ? 0 : d / max, max);
    }

    public static Color FromHsv(double h, double s, double v)
    {
        double c = v * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - c;
        (double r, double g, double b) = (h % 360) switch
        {
            < 60 => (c, x, 0d),
            < 120 => (x, c, 0d),
            < 180 => (0d, c, x),
            < 240 => (0d, x, c),
            < 300 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }
}
