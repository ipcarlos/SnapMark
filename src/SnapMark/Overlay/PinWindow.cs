using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using SnapMark.Core;

namespace SnapMark.Overlay;

/// <summary>
/// Image pinned on top of everything. Drag to move, wheel to zoom, double-click or Esc to close,
/// right-click for actions. Sized in physical pixels so 100% is pixel-exact.
/// </summary>
public sealed class PinWindow : Window
{
    private readonly BitmapSource _image;
    private readonly Rectangle _frame;
    private readonly Border _zoomBadge;
    private readonly TextBlock _zoomText;
    private readonly System.Windows.Threading.DispatcherTimer _badgeTimer;
    private Int32Rect _rect; // physical
    private double _zoom = 1;

    public PinWindow(BitmapSource image, Int32Rect? screenRect)
    {
        _image = image;
        Title = Tr.SnapMarkPin;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        Background = Brushes.Black;
        UseLayoutRounding = true;
        Cursor = Cursors.SizeAll;
        Left = -32000; Top = -32000; Width = 10; Height = 10;

        if (screenRect is Int32Rect r && r.Width == image.PixelWidth && r.Height == image.PixelHeight)
        {
            _rect = r;
        }
        else
        {
            Native.GetCursorPos(out var c);
            var wa = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)).WorkingArea;
            int w = Math.Min(image.PixelWidth, (int)(wa.Width * 0.8)), h = (int)Math.Round(w * (double)image.PixelHeight / image.PixelWidth);
            _zoom = w / (double)image.PixelWidth;
            _rect = new Int32Rect(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2, w, h);
        }

        var grid = new Grid();
        var img = new Image { Source = image, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        grid.Children.Add(img);
        _frame = new Rectangle { Stroke = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)), StrokeThickness = 2, IsHitTestVisible = false };
        grid.Children.Add(_frame);
        _zoomText = new TextBlock { Foreground = Brushes.White, FontSize = 12 };
        _zoomBadge = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x20, 0x20, 0x20)), CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(6), Child = _zoomText,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Visibility = Visibility.Collapsed, IsHitTestVisible = false,
        };
        grid.Children.Add(_zoomBadge);
        Content = grid;

        _badgeTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        _badgeTimer.Tick += (_, _) => { _zoomBadge.Visibility = Visibility.Collapsed; _badgeTimer.Stop(); };

        ContextMenu = BuildMenu();
        Languages.OnChange(this, () => ContextMenu = BuildMenu());
        SourceInitialized += (_, _) =>
        {
            HwndSource.FromHwnd(Handle)?.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (msg == Native.WM_DPICHANGED) handled = true;
                return IntPtr.Zero;
            });
            Apply();
        };
        Loaded += (_, _) => Apply();
        MouseEnter += (_, _) => _frame.Opacity = 1;
        MouseLeave += (_, _) => _frame.Opacity = 0.35;
        _frame.Opacity = 0.35;
    }

    private IntPtr Handle => new WindowInteropHelper(this).Handle;

    private void Apply() =>
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, _rect.X, _rect.Y, _rect.Width, _rect.Height, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);

    private ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();
        void Add(string text, Action act)
        {
            var mi = new MenuItem { Header = text };
            mi.Click += (_, _) => act();
            menu.Items.Add(mi);
        }
        Add(Tr.Copy, () => Output.CopyImage(_image));
        Add(Tr.SaveAs, () => Output.SaveWithDialog(this, _image));
        Add(Tr.Edit, () => { App.Current.OpenEditor(_image, null, null, null); Close(); });
        Add(Tr.ActualSize, () => SetZoom(1, null));
        menu.Items.Add(new Separator());
        Add(Tr.Close, Close);
        return menu;
    }

    private void SetZoom(double zoom, Point? anchorPhys)
    {
        zoom = Math.Clamp(zoom, 0.1, 8);
        int w = Math.Max(16, (int)Math.Round(_image.PixelWidth * zoom));
        int h = Math.Max(16, (int)Math.Round(_image.PixelHeight * zoom));
        var a = anchorPhys ?? new Point(_rect.X + _rect.Width / 2.0, _rect.Y + _rect.Height / 2.0);
        double fx = (a.X - _rect.X) / _rect.Width, fy = (a.Y - _rect.Y) / _rect.Height;
        _rect = new Int32Rect((int)Math.Round(a.X - fx * w), (int)Math.Round(a.Y - fy * h), w, h);
        _zoom = zoom;
        Apply();
        _zoomText.Text = $"{Math.Round(zoom * 100)}%";
        _zoomBadge.Visibility = Visibility.Visible;
        _badgeTimer.Stop();
        _badgeTimer.Start();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        Native.GetCursorPos(out var c);
        SetZoom(_zoom * (e.Delta > 0 ? 1.1 : 1 / 1.1), new Point(c.X, c.Y));
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { Close(); return; }
        try { DragMove(); } catch (InvalidOperationException) { }
        // Sync our physical rect after the move.
        Native.GetWindowRect(Handle, out var r);
        _rect = new Int32Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
        else if (e.Key == Key.C && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) Output.CopyImage(_image);
    }
}
