using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace SnapMark.Editor;

/// <summary>
/// Transparent layer over the image (image pixel coordinates) for the background "Refine" brush: shows the stroke
/// being painted and a round cursor, and hands the finished stroke over as a coverage mask.
/// </summary>
public sealed class MaskBrushLayer : FrameworkElement
{
    private readonly List<Point> _points = new();
    private Point? _mouse;
    private bool _drawing;

    /// <summary>Brush radius in image pixels.</summary>
    public double Radius { get; set; } = 20;
    /// <summary>true: paint background (erase from the subject); false: paint subject (restore).</summary>
    public bool ToBackground { get; set; } = true;
    public bool Protect { get; set; }
    public bool Pick { get; set; }
    public event Action<Point>? Picked;
    public double Zoom { get; set; } = 1;
    /// <summary>Busy while the previous stroke is processed: strokes are ignored.</summary>
    public bool Busy { get; set; }

    /// <summary>Stroke finished: coverage (0..255) at image size, and the radius used.</summary>
    public event Action<byte[], double>? StrokeCompleted;

    public MaskBrushLayer()
    {
        Cursor = Cursors.None;
        Focusable = false;
    }

    // Hit-test the whole area even where nothing is drawn.
    protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Busy) return;
        if (Pick) { e.Handled = true; Picked?.Invoke(e.GetPosition(this)); return; }
        _drawing = true;
        _points.Clear();
        _points.Add(e.GetPosition(this));
        CaptureMouse();
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        _mouse = p;
        if (_drawing && (_points.Count == 0 || (p - _points[^1]).Length >= Math.Max(1, Radius / 6))) _points.Add(p);
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        if (!_drawing) { _mouse = null; InvalidateVisual(); }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_drawing) return;
        _drawing = false;
        ReleaseMouseCapture();
        int w = (int)Math.Round(ActualWidth), h = (int)Math.Round(ActualHeight);
        if (w > 0 && h > 0 && _points.Count > 0) StrokeCompleted?.Invoke(Rasterize(w, h), Radius);
        e.Handled = true;
    }

    /// <summary>Clears the painted stroke (after it has been applied).</summary>
    public void ClearStroke()
    {
        _points.Clear();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Pick) return;
        var color = Protect ? Color.FromArgb(0x80, 56, 189, 248) : ToBackground ? Color.FromArgb(0x70, 0xEF, 0x44, 0x44) : Color.FromArgb(0x70, 0x22, 0xC5, 0x5E);
        if (_points.Count > 0)
        {
            var pen = new Pen(new SolidColorBrush(color), Radius * 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(_points[0], false, false);
                if (_points.Count == 1) c.LineTo(_points[0] + new Vector(0.01, 0), true, true);
                for (int i = 1; i < _points.Count; i++) c.LineTo(_points[i], true, true);
            }
            dc.DrawGeometry(null, pen, g);
        }
        if (_mouse is Point m)
        {
            double t = 1.5 / Math.Max(0.05, Zoom);
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)), t * 2), m, Radius, Radius);
            dc.DrawEllipse(null, new Pen(Brushes.White, t), m, Radius, Radius);
            var dot = Protect ? Colors.DeepSkyBlue : ToBackground ? Color.FromRgb(0xEF, 0x44, 0x44) : Color.FromRgb(0x22, 0xC5, 0x5E);
            dc.DrawEllipse(new SolidColorBrush(dot), null, m, 2.5 * t, 2.5 * t);
        }
    }

    /// <summary>Stamps soft-edged discs along the stroke into a byte coverage mask.</summary>
    private byte[] Rasterize(int w, int h)
    {
        var cov = new byte[w * h];
        double r = Math.Max(1, Radius), step = Math.Max(0.5, r / 4);
        void Stamp(Point c)
        {
            int xa = Math.Max(0, (int)(c.X - r - 1)), xb = Math.Min(w - 1, (int)(c.X + r + 1));
            int ya = Math.Max(0, (int)(c.Y - r - 1)), yb = Math.Min(h - 1, (int)(c.Y + r + 1));
            for (int y = ya; y <= yb; y++)
            for (int x = xa; x <= xb; x++)
            {
                double d = Math.Sqrt((x + 0.5 - c.X) * (x + 0.5 - c.X) + (y + 0.5 - c.Y) * (y + 0.5 - c.Y));
                double a = Math.Clamp(r + 0.5 - d, 0, 1); // 1 px anti-aliased edge
                byte v = (byte)(a * 255);
                int i = y * w + x;
                if (v > cov[i]) cov[i] = v;
            }
        }
        Stamp(_points[0]);
        for (int i = 1; i < _points.Count; i++)
        {
            var a = _points[i - 1]; var b = _points[i];
            double len = (b - a).Length;
            int n = Math.Max(1, (int)Math.Ceiling(len / step));
            for (int k = 1; k <= n; k++) Stamp(a + (b - a) * (k / (double)n));
        }
        return cov;
    }
}
