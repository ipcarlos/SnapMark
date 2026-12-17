using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using SnapMark.Core;
using SnapMark.UI;

namespace SnapMark.Overlay;

/// <summary>
/// Full virtual-screen window showing a frozen, dimmed screenshot.
/// Idle: crosshair + magnifier (colour + coordinates), hovered window highlighted, Shift = smart ruler, C = copy colour.
/// Drag: new selection, which then stays adjustable (handles, arrows) until confirmed with Enter / ✓ / double-click.
/// Everything is tracked in physical pixels relative to the virtual screen origin.
/// </summary>
public sealed class CaptureOverlay : Window
{
    private const double MagSize = 116;
    private const int MagPixels = 15;
    private const int RulerTolerance = 30;

    private enum Phase { Idle, Selecting, Adjusting }
    private enum AdjustMode { None, Move, Resize }

    private readonly BitmapSource _shot;
    private readonly Int32Rect _vs;
    private readonly List<Int32Rect> _windows;   // physical, absolute, topmost first

    private readonly Canvas _canvas = new() { IsHitTestVisible = false };
    private readonly Canvas _ui = new();
    private readonly RectangleGeometry _full = new();
    private readonly RectangleGeometry _hole = new(Rect.Empty);
    private readonly Rectangle _selBorder;
    private readonly Rectangle[] _handles = new Rectangle[8];
    private readonly Line _hLine, _vLine, _rulerH, _rulerV;
    private readonly Border _label, _mag, _hint, _toast, _actions;
    private readonly TextBlock _labelText, _hintText, _toastText, _magText;
    private readonly Border _magSwatch;
    private readonly ImageBrush _magBrush;

    private Phase _phase;
    private AdjustMode _adjust;
    private Point _cur;            // physical, relative
    private Point _start;          // physical, relative (selection anchor)
    private Point _dragFrom;
    private Int32Rect _sel;        // adjusting selection (physical, relative)
    private Int32Rect _selOrig;
    private int _hx, _hy;
    private Int32Rect? _hover;
    private byte[]? _px;
    private bool _closing;

    private static readonly (int Hx, int Hy)[] HandleDirs = { (-1, -1), (0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0) };

    /// <summary>Cropped image and its rectangle in absolute physical screen coordinates.</summary>
    public event Action<BitmapSource, Int32Rect>? Captured;

    /// <summary>Same data, for "Copy": puts it on the clipboard without opening anything. Returns false if the clipboard is busy.</summary>
    public Func<BitmapSource, Int32Rect, bool>? CopyRequested;

    public CaptureOverlay(BitmapSource shot, Int32Rect virtualScreen, List<Int32Rect> windows)
    {
        _shot = shot;
        _vs = virtualScreen;
        _windows = windows;

        Title = Tr.SnapMarkCapture;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        Background = Brushes.Black;
        Cursor = Cursors.Cross;
        UseLayoutRounding = true;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        Left = 0; Top = 0; Width = 200; Height = 200;

        var root = new Grid();
        var img = new Image { Source = shot, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
        root.Children.Add(img);

        var dimGeom = new GeometryGroup { FillRule = FillRule.EvenOdd };
        dimGeom.Children.Add(_full);
        dimGeom.Children.Add(_hole);
        root.Children.Add(new Path { Data = dimGeom, Fill = new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0)), IsHitTestVisible = false });
        root.Children.Add(_canvas);
        root.Children.Add(_ui);

        var accent = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));
        var guide = new SolidColorBrush(Color.FromArgb(0xA0, 255, 255, 255));
        _hLine = new Line { Stroke = guide, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 4 } };
        _vLine = new Line { Stroke = guide, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 4 } };
        _rulerH = new Line { Stroke = accent, StrokeThickness = 1.5, Visibility = Visibility.Collapsed };
        _rulerV = new Line { Stroke = accent, StrokeThickness = 1.5, Visibility = Visibility.Collapsed };
        _selBorder = new Rectangle { Stroke = accent, StrokeThickness = 1.5, Visibility = Visibility.Collapsed };
        for (int i = 0; i < 8; i++)
            _handles[i] = new Rectangle { Width = 9, Height = 9, Fill = Brushes.White, Stroke = accent, StrokeThickness = 1.5, Visibility = Visibility.Collapsed };

        _label = Pill(out _labelText, 12);
        _label.Visibility = Visibility.Collapsed;
        Typography.SetNumeralAlignment(_labelText, FontNumeralAlignment.Tabular);

        // Magnifier with colour + coordinates.
        _magBrush = new ImageBrush(shot) { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(_magBrush, BitmapScalingMode.NearestNeighbor);
        var magGrid = new Grid { Width = MagSize, Height = MagSize };
        var magRect = new Rectangle { Fill = _magBrush };
        RenderOptions.SetBitmapScalingMode(magRect, BitmapScalingMode.NearestNeighbor);
        magGrid.Children.Add(magRect);
        double cell = MagSize / MagPixels;
        magGrid.Children.Add(new Rectangle { Width = cell, Height = cell, Stroke = Brushes.White, StrokeThickness = 1 });
        _magSwatch = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), BorderBrush = Brushes.White, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 6, 0) };
        _magText = new TextBlock { Foreground = Brushes.White, FontSize = 11, FontFamily = new FontFamily("Consolas") };
        var magInfo = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 4, 6, 5) };
        magInfo.Children.Add(_magSwatch);
        magInfo.Children.Add(_magText);
        var magStack = new StackPanel();
        magStack.Children.Add(new Border { CornerRadius = new CornerRadius(6, 6, 0, 0), ClipToBounds = true, Child = magGrid });
        magStack.Children.Add(magInfo);
        _mag = new Border
        {
            BorderBrush = Brushes.White, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x1E, 0x1E, 0x1E)), Child = magStack,
        };

        _hint = Pill(out _hintText, 13);
        _hint.Padding = new Thickness(14, 8, 14, 8);
        _toast = Pill(out _toastText, 14);
        _toast.Padding = new Thickness(16, 10, 16, 10);
        _toast.Visibility = Visibility.Collapsed;

        // Confirm / cancel bar for the adjustable selection.
        var bar = new StackPanel { Orientation = Orientation.Horizontal };
        bar.Children.Add(ActionButton(Tr.CancelEsc, "M6,6 L18,18 M18,6 L6,18", null, "CaptureBarCancel", ResetToIdle));
        bar.Children.Add(ActionButton(Tr.CopyCaptureCtrlC, "M9,9 H19 V20 H9 Z M15,9 V4 H5 V15 H9", Tr.Copy, "CaptureBarCopy", CopySelection));
        bar.Children.Add(ActionButton(Tr.CaptureEnter, "M5,12.5 L10,17.5 L19,7", Tr.Capture, "CaptureBarConfirm", () => Confirm(_sel)));
        _actions = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x2C, 0x2C, 0x2C)), CornerRadius = new CornerRadius(9),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x20, 255, 255, 255)), BorderThickness = new Thickness(1),
            Padding = new Thickness(2, 5, 2, 5), Child = bar, Visibility = Visibility.Collapsed, Cursor = Cursors.Arrow,
        };

        _canvas.Children.Add(_hLine);
        _canvas.Children.Add(_vLine);
        _canvas.Children.Add(_selBorder);
        foreach (var h in _handles) _canvas.Children.Add(h);
        _canvas.Children.Add(_rulerH);
        _canvas.Children.Add(_rulerV);
        _canvas.Children.Add(_hint);
        _canvas.Children.Add(_label);
        _canvas.Children.Add(_mag);
        _canvas.Children.Add(_toast);
        _ui.Children.Add(_actions);
        Content = root;

        SourceInitialized += (_, _) =>
        {
            HwndSource.FromHwnd(Handle)?.AddHook(WndProc);
            Place();
        };
        Loaded += (_, _) =>
        {
            Place();
            Native.ForceForeground(Handle);
            Activate();
            Focus();
            Native.GetCursorPos(out var p);
            _cur = new Point(Math.Clamp(p.X - _vs.X, 0, _vs.Width - 1), Math.Clamp(p.Y - _vs.Y, 0, _vs.Height - 1));
            Relayout();
        };
        ContentRendered += (_, _) => Place();
        SizeChanged += (_, _) => Relayout();
    }

    private static Border Pill(out TextBlock text, double size)
    {
        text = new TextBlock { Foreground = Brushes.White, FontSize = size };
        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x1E, 0x1E, 0x1E)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 3, 7, 3),
            Child = text,
        };
    }

    private static Button ActionButton(string tip, string icon, string? label, string style, Action act)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new GlyphIcon { Data = Geometry.Parse(icon), Width = 16, Height = 16 });
        if (label != null) content.Children.Add(new TextBlock { Text = label, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        var b = new Button
        {
            Style = (Style)Application.Current.FindResource(style),
            Content = content, ToolTip = tip,
            Padding = label != null ? new Thickness(12, 0, 12, 0) : new Thickness(0),
        };
        b.Click += (_, _) => act();
        return b;
    }

    private IntPtr Handle => new WindowInteropHelper(this).Handle;

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Spanning monitors with different DPI: never let WPF resize us.
        if (msg == Native.WM_DPICHANGED) handled = true;
        return IntPtr.Zero;
    }

    private void Place() =>
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, _vs.X, _vs.Y, _vs.Width, _vs.Height, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);

    private double Fx => ActualWidth > 0 ? _vs.Width / ActualWidth : 1;
    private double Fy => ActualHeight > 0 ? _vs.Height / ActualHeight : 1;

    private Point ToPhys(Point dip) => new(Math.Clamp(dip.X * Fx, 0, _vs.Width - 1), Math.Clamp(dip.Y * Fy, 0, _vs.Height - 1));
    private Rect ToDip(Int32Rect r) => new(r.X / Fx, r.Y / Fy, r.Width / Fx, r.Height / Fy);

    private Int32Rect PhysRect(Point a, Point b)
    {
        int x1 = (int)Math.Floor(Math.Min(a.X, b.X)), y1 = (int)Math.Floor(Math.Min(a.Y, b.Y));
        int x2 = (int)Math.Ceiling(Math.Max(a.X, b.X)), y2 = (int)Math.Ceiling(Math.Max(a.Y, b.Y));
        x1 = Math.Clamp(x1, 0, _vs.Width); x2 = Math.Clamp(x2, 0, _vs.Width);
        y1 = Math.Clamp(y1, 0, _vs.Height); y2 = Math.Clamp(y2, 0, _vs.Height);
        return new Int32Rect(x1, y1, x2 - x1, y2 - y1);
    }

    // ───────────────────────────── Pixels (colour picker / ruler) ─────────────────────────────

    private byte[] Px
    {
        get
        {
            if (_px == null)
            {
                _px = new byte[_vs.Width * _vs.Height * 4];
                _shot.CopyPixels(_px, _vs.Width * 4, 0);
            }
            return _px;
        }
    }

    private Color PixelAt(int x, int y)
    {
        int o = (Math.Clamp(y, 0, _vs.Height - 1) * _vs.Width + Math.Clamp(x, 0, _vs.Width - 1)) * 4;
        var p = Px;
        return Color.FromRgb(p[o + 2], p[o + 1], p[o]);
    }

    private static int Diff(Color a, Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);

    /// <summary>Smart ruler: how far the colour under the cursor extends left/right/up/down.</summary>
    private (int L, int R, int T, int B) MeasureAt(int x, int y)
    {
        var c0 = PixelAt(x, y);
        int l = x, r = x, t = y, b = y;
        while (l > 0 && Diff(PixelAt(l - 1, y), c0) <= RulerTolerance) l--;
        while (r < _vs.Width - 1 && Diff(PixelAt(r + 1, y), c0) <= RulerTolerance) r++;
        while (t > 0 && Diff(PixelAt(x, t - 1), c0) <= RulerTolerance) t--;
        while (b < _vs.Height - 1 && Diff(PixelAt(x, b + 1), c0) <= RulerTolerance) b++;
        return (l, r, t, b);
    }

    // ───────────────────────────── Layout ─────────────────────────────

    private void Relayout()
    {
        _full.Rect = new Rect(0, 0, ActualWidth, ActualHeight);
        UpdateVisuals();
    }

    private void PlaceHint(string text)
    {
        _hintText.Text = text;
        var primary = System.Windows.Forms.Screen.PrimaryScreen?.Bounds ?? new System.Drawing.Rectangle(_vs.X, _vs.Y, _vs.Width, _vs.Height);
        _hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(_hint, (primary.X - _vs.X + primary.Width / 2.0) / Fx - _hint.DesiredSize.Width / 2);
        Canvas.SetTop(_hint, (primary.Y - _vs.Y) / Fy + 24);
    }

    private void ShowSelection(Int32Rect r, bool handles)
    {
        var rd = ToDip(r);
        _hole.Rect = rd;
        _selBorder.Visibility = Visibility.Visible;
        Canvas.SetLeft(_selBorder, rd.X - 0.75);
        Canvas.SetTop(_selBorder, rd.Y - 0.75);
        _selBorder.Width = rd.Width + 1.5;
        _selBorder.Height = rd.Height + 1.5;

        for (int i = 0; i < 8; i++)
        {
            var (hx, hy) = HandleDirs[i];
            _handles[i].Visibility = handles ? Visibility.Visible : Visibility.Collapsed;
            Canvas.SetLeft(_handles[i], rd.X + (hx + 1) * rd.Width / 2 - 4.5);
            Canvas.SetTop(_handles[i], rd.Y + (hy + 1) * rd.Height / 2 - 4.5);
        }

        _labelText.Text = $"{r.Width} × {r.Height}";
        _label.Visibility = Visibility.Visible;
        _label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double ly = rd.Y - _label.DesiredSize.Height - 8;
        if (ly < 4) ly = rd.Y + 8;
        Canvas.SetLeft(_label, Math.Max(4, rd.X));
        Canvas.SetTop(_label, ly);
    }

    private void HideSelection()
    {
        _hole.Rect = Rect.Empty;
        _selBorder.Visibility = Visibility.Collapsed;
        foreach (var h in _handles) h.Visibility = Visibility.Collapsed;
        _label.Visibility = Visibility.Collapsed;
    }

    private void UpdateVisuals()
    {
        double fx = Fx, fy = Fy;
        var curDip = new Point(_cur.X / fx, _cur.Y / fy);
        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        _rulerH.Visibility = _rulerV.Visibility = Visibility.Collapsed;
        _actions.Visibility = Visibility.Collapsed;
        bool showMag = true;

        switch (_phase)
        {
            case Phase.Selecting:
                ShowSelection(PhysRect(_start, _cur), false);
                _hLine.Visibility = _vLine.Visibility = Visibility.Collapsed;
                _hint.Visibility = Visibility.Collapsed;
                break;

            case Phase.Adjusting:
                ShowSelection(_sel, true);
                _hLine.Visibility = _vLine.Visibility = Visibility.Collapsed;
                _hint.Visibility = Visibility.Visible;
                PlaceHint(Tr.AdjustCaptureHint);
                PlaceActions();
                showMag = _adjust == AdjustMode.Resize;
                break;

            default:
            {
                _hint.Visibility = Visibility.Visible;
                PlaceHint(Tr.SelectCaptureHint);
                _hLine.Visibility = _vLine.Visibility = Visibility.Visible;
                double y = Math.Floor(curDip.Y) + 0.5, x = Math.Floor(curDip.X) + 0.5;
                _hLine.X1 = 0; _hLine.X2 = ActualWidth; _hLine.Y1 = _hLine.Y2 = y;
                _vLine.Y1 = 0; _vLine.Y2 = ActualHeight; _vLine.X1 = _vLine.X2 = x;

                if (shift)
                {
                    // Smart ruler: measures the area of uniform colour around the cursor.
                    HideSelection();
                    _hLine.Visibility = _vLine.Visibility = Visibility.Collapsed;
                    var (l, r, t, b) = MeasureAt((int)_cur.X, (int)_cur.Y);
                    _rulerH.Visibility = _rulerV.Visibility = Visibility.Visible;
                    _rulerH.X1 = l / fx; _rulerH.X2 = (r + 1) / fx; _rulerH.Y1 = _rulerH.Y2 = y;
                    _rulerV.Y1 = t / fy; _rulerV.Y2 = (b + 1) / fy; _rulerV.X1 = _rulerV.X2 = x;
                    _labelText.Text = $"{r - l + 1} × {b - t + 1}";
                    _label.Visibility = Visibility.Visible;
                    Canvas.SetLeft(_label, curDip.X + 10);
                    Canvas.SetTop(_label, curDip.Y - 30);
                }
                else
                {
                    _hover = WindowAt(_cur);
                    if (_hover is Int32Rect w) ShowSelection(w, false);
                    else HideSelection();
                }
                break;
            }
        }

        // Magnifier with pixel colour and coordinates.
        _mag.Visibility = showMag ? Visibility.Visible : Visibility.Collapsed;
        if (!showMag) return;
        int px = (int)_cur.X, py = (int)_cur.Y;
        var col = PixelAt(px, py);
        _magSwatch.Background = new SolidColorBrush(col);
        _magText.Text = $"#{col.R:X2}{col.G:X2}{col.B:X2}  {px + _vs.X},{py + _vs.Y}";
        _magBrush.Viewbox = new Rect(px - MagPixels / 2, py - MagPixels / 2, MagPixels, MagPixels);
        _mag.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double mw = _mag.DesiredSize.Width, mh = _mag.DesiredSize.Height;
        double mx = curDip.X + 22, my = curDip.Y + 22;
        if (mx + mw > ActualWidth - 4) mx = curDip.X - 22 - mw;
        if (my + mh > ActualHeight - 4) my = curDip.Y - 22 - mh;
        Canvas.SetLeft(_mag, mx);
        Canvas.SetTop(_mag, my);
    }

    private void PlaceActions()
    {
        var rd = ToDip(_sel);
        _actions.Visibility = Visibility.Visible;
        _actions.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = _actions.DesiredSize.Width, h = _actions.DesiredSize.Height;
        double x = Math.Clamp(rd.Right - w, 4, Math.Max(4, ActualWidth - w - 4));
        double y = rd.Bottom + 8;
        if (y + h > ActualHeight - 4) y = rd.Y - h - 8;
        if (y < 4) y = rd.Bottom - h - 8;
        Canvas.SetLeft(_actions, x);
        Canvas.SetTop(_actions, y);
    }

    /// <summary>Topmost window under a point (physical, relative to the virtual screen), clipped to the screen.</summary>
    private Int32Rect? WindowAt(Point rel)
    {
        int ax = (int)rel.X + _vs.X, ay = (int)rel.Y + _vs.Y;
        foreach (var w in _windows)
        {
            if (ax < w.X || ay < w.Y || ax >= w.X + w.Width || ay >= w.Y + w.Height) continue;
            int x1 = Math.Max(w.X - _vs.X, 0), y1 = Math.Max(w.Y - _vs.Y, 0);
            int x2 = Math.Min(w.X + w.Width - _vs.X, _vs.Width), y2 = Math.Min(w.Y + w.Height - _vs.Y, _vs.Height);
            if (x2 - x1 < 8 || y2 - y1 < 8) return null;
            return new Int32Rect(x1, y1, x2 - x1, y2 - y1);
        }
        return null;
    }

    // ───────────────────────────── Adjusting helpers ─────────────────────────────

    private (int Hx, int Hy)? HandleAt(Point dip)
    {
        var rd = ToDip(_sel);
        foreach (var (hx, hy) in HandleDirs)
        {
            double x = rd.X + (hx + 1) * rd.Width / 2, y = rd.Y + (hy + 1) * rd.Height / 2;
            if (Math.Abs(dip.X - x) <= 8 && Math.Abs(dip.Y - y) <= 8) return (hx, hy);
        }
        return null;
    }

    private static Cursor CursorFor(int hx, int hy) => (hx, hy) switch
    {
        (0, _) => Cursors.SizeNS,
        (_, 0) => Cursors.SizeWE,
        _ when hx == hy => Cursors.SizeNWSE,
        _ => Cursors.SizeNESW,
    };

    private void ResetToIdle()
    {
        _phase = Phase.Idle;
        _adjust = AdjustMode.None;
        ReleaseMouseCapture();
        Cursor = Cursors.Cross;
        UpdateVisuals();
    }

    private void Confirm(Int32Rect r)
    {
        if (_closing || r.Width < 1 || r.Height < 1) return;
        _closing = true;
        var crop = ImageTools.Crop(_shot, r);
        Hide();
        Captured?.Invoke(crop, new Int32Rect(r.X + _vs.X, r.Y + _vs.Y, r.Width, r.Height));
        Close();
    }

    private void CopySelection()
    {
        if (_closing || _sel.Width < 1 || _sel.Height < 1) return;
        // Out of the way at once; it only comes back (selection intact) if the copy failed.
        _closing = true;
        Hide();
        bool ok = CopyRequested?.Invoke(ImageTools.Crop(_shot, _sel), new Int32Rect(_sel.X + _vs.X, _sel.Y + _vs.Y, _sel.Width, _sel.Height)) == true;
        if (ok) { Close(); return; }
        _closing = false;
        Show();
        Activate();
        var rd = ToDip(_sel);
        ShowToast(Tr.ClipboardIsBusyTryAgain, new Point(rd.X + rd.Width / 2, rd.Y + rd.Height / 2), false);
    }

    /// <summary>Message centred on a point; with <paramref name="close"/> the overlay closes right after, else the message just goes away.</summary>
    private void ShowToast(string text, Point centre, bool close)
    {
        _toastText.Text = text;
        _toast.Visibility = Visibility.Visible;
        _toast.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(_toast, centre.X - _toast.DesiredSize.Width / 2);
        Canvas.SetTop(_toast, Math.Max(4, centre.Y - _toast.DesiredSize.Height / 2));
        if (close) _closing = true;
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(close ? 650 : 1500) };
        t.Tick += (_, _) => { t.Stop(); if (close) Close(); else if (!_closing) _toast.Visibility = Visibility.Collapsed; };
        t.Start();
    }

    private void CopyColour()
    {
        var c = PixelAt((int)_cur.X, (int)_cur.Y);
        var hex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        Output.CopyText(hex);
        ShowToast(Tr.Spanish ? $"Copiado {hex}" : $"Copied {hex}", new Point(_cur.X / Fx, _cur.Y / Fy - 50), true);
    }

    // ───────────────────────────── Input ─────────────────────────────

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_closing) return;
        var dip = e.GetPosition(this);
        _cur = ToPhys(dip);

        if (_phase == Phase.Adjusting)
        {
            if (_adjust == AdjustMode.Move)
            {
                int dx = (int)Math.Round(_cur.X - _dragFrom.X), dy = (int)Math.Round(_cur.Y - _dragFrom.Y);
                _sel = new Int32Rect(Math.Clamp(_selOrig.X + dx, 0, _vs.Width - _selOrig.Width),
                    Math.Clamp(_selOrig.Y + dy, 0, _vs.Height - _selOrig.Height), _selOrig.Width, _selOrig.Height);
            }
            else if (_adjust == AdjustMode.Resize)
            {
                int l = _selOrig.X, t = _selOrig.Y, r = _selOrig.X + _selOrig.Width, b = _selOrig.Y + _selOrig.Height;
                int cx = (int)Math.Round(_cur.X), cy = (int)Math.Round(_cur.Y);
                if (_hx == -1) l = Math.Min(cx, r - 4);
                if (_hx == 1) r = Math.Max(cx + 1, l + 4);
                if (_hy == -1) t = Math.Min(cy, b - 4);
                if (_hy == 1) b = Math.Max(cy + 1, t + 4);
                _sel = new Int32Rect(l, t, Math.Min(r, _vs.Width) - l, Math.Min(b, _vs.Height) - t);
            }
            else
            {
                Cursor = HandleAt(dip) is { } h ? CursorFor(h.Hx, h.Hy) : ToDip(_sel).Contains(dip) ? Cursors.SizeAll : Cursors.Cross;
            }
        }
        UpdateVisuals();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (_closing) return;
        var dip = e.GetPosition(this);
        _cur = ToPhys(dip);

        if (_phase == Phase.Adjusting)
        {
            if (HandleAt(dip) is { } h)
            {
                _adjust = AdjustMode.Resize; _hx = h.Hx; _hy = h.Hy;
            }
            else if (ToDip(_sel).Contains(dip))
            {
                if (e.ClickCount == 2) { Confirm(_sel); return; }
                _adjust = AdjustMode.Move;
            }
            else
            {
                // Click outside: start a brand-new selection.
                _phase = Phase.Selecting;
                _start = _cur;
                CaptureMouse();
                UpdateVisuals();
                return;
            }
            _selOrig = _sel;
            _dragFrom = _cur;
            CaptureMouse();
            return;
        }

        _phase = Phase.Selecting;
        _start = _cur;
        CaptureMouse();
        UpdateVisuals();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_closing) return;
        ReleaseMouseCapture();
        _cur = ToPhys(e.GetPosition(this));

        if (_phase == Phase.Adjusting)
        {
            _adjust = AdjustMode.None;
            UpdateVisuals();
            return;
        }
        if (_phase != Phase.Selecting) return;

        var r = PhysRect(_start, _cur);
        if (r.Width < 4 || r.Height < 4)
        {
            // A click: capture the highlighted window, or the whole monitor on the desktop.
            if (WindowAt(_start) is Int32Rect win) { Confirm(win); return; }
            Native.GetCursorPos(out var p);
            var b = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y)).Bounds;
            int x = Math.Max(0, b.X - _vs.X), y = Math.Max(0, b.Y - _vs.Y);
            Confirm(new Int32Rect(x, y, Math.Min(b.Width, _vs.Width - x), Math.Min(b.Height, _vs.Height - y)));
            return;
        }

        _sel = r;
        _phase = Phase.Adjusting;
        UpdateVisuals();
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        if (_closing) return;
        if (_phase != Phase.Idle) ResetToIdle();
        else Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_closing) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        e.Handled = true;

        switch (key)
        {
            case Key.Escape:
                if (_phase != Phase.Idle) ResetToIdle(); else Close();
                return;
            case Key.Enter when _phase == Phase.Adjusting:
                Confirm(_sel);
                return;
            case Key.C when _phase == Phase.Adjusting && ctrl:
                CopySelection();
                return;
            case Key.C when _phase == Phase.Idle && !ctrl:
                CopyColour();
                return;
            case Key.LeftShift or Key.RightShift:
                UpdateVisuals();
                return;
            case Key.Left or Key.Right or Key.Up or Key.Down when _phase == Phase.Adjusting:
            {
                int step = shift ? 10 : 1;
                int dx = key == Key.Left ? -step : key == Key.Right ? step : 0;
                int dy = key == Key.Up ? -step : key == Key.Down ? step : 0;
                if (ctrl)
                    _sel = new Int32Rect(_sel.X, _sel.Y, Math.Clamp(_sel.Width + dx, 4, _vs.Width - _sel.X), Math.Clamp(_sel.Height + dy, 4, _vs.Height - _sel.Y));
                else
                    _sel = new Int32Rect(Math.Clamp(_sel.X + dx, 0, _vs.Width - _sel.Width), Math.Clamp(_sel.Y + dy, 0, _vs.Height - _sel.Height), _sel.Width, _sel.Height);
                UpdateVisuals();
                return;
            }
            case Key.Left or Key.Right or Key.Up or Key.Down when _phase == Phase.Idle:
            {
                // Pixel-precise cursor positioning with the keyboard.
                int step = shift ? 10 : 1;
                Native.GetCursorPos(out var p);
                SetCursorPos(p.X + (key == Key.Left ? -step : key == Key.Right ? step : 0),
                             p.Y + (key == Key.Up ? -step : key == Key.Down ? step : 0));
                return;
            }
        }
        e.Handled = false;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.Key is Key.LeftShift or Key.RightShift) UpdateVisuals();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);
}
