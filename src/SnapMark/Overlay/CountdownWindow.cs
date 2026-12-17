using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using SnapMark.Core;

namespace SnapMark.Overlay;

/// <summary>Click-through countdown badge for delayed captures (lets you open menus meanwhile).</summary>
public sealed class CountdownWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly TextBlock _number;
    private int _left;

    public event Action? Finished;

    public CountdownWindow(int seconds)
    {
        _left = seconds;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        IsHitTestVisible = false;
        Left = -32000; Top = -32000;

        _number = new TextBlock
        {
            Text = seconds.ToString(), Foreground = Brushes.White, FontSize = 34, FontWeight = FontWeights.SemiBold,
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), HorizontalAlignment = HorizontalAlignment.Center,
        };
        var label = new TextBlock
        {
            Text = "Capturing…", Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xB8, 0xB8)), FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var stack = new StackPanel();
        stack.Children.Add(_number);
        stack.Children.Add(label);
        Content = new Border
        {
            Margin = new Thickness(16), Padding = new Thickness(22, 10, 22, 12), CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x2C, 0x2C, 0x2C)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x20, 255, 255, 255)), BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Opacity = 0.35 },
            Child = stack,
        };

        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            long ex = GetWindowLongPtr(h, -20).ToInt64();
            SetWindowLongPtr(h, -20, new IntPtr(ex | 0x20 /*TRANSPARENT*/ | 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/));
        };
        Loaded += (_, _) => { Place(); _timer.Start(); };
        _timer.Tick += (_, _) =>
        {
            _left--;
            if (_left <= 0)
            {
                _timer.Stop();
                Close();
                Finished?.Invoke();
                return;
            }
            _number.Text = _left.ToString();
        };
    }

    private void Place()
    {
        var h = new WindowInteropHelper(this).Handle;
        Native.GetWindowRect(h, out var r);
        Native.GetCursorPos(out var c);
        var wa = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)).WorkingArea;
        int w = r.Right - r.Left, hh = r.Bottom - r.Top;
        Native.SetWindowPos(h, Native.HWND_TOPMOST, wa.X + (wa.Width - w) / 2, wa.Bottom - hh - 24, w, hh, Native.SWP_NOACTIVATE);
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr value);
}
