using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SnapMark.Core;
using SnapMark.UI;

namespace SnapMark.Overlay;

/// <summary>Small floating card shown after a capture (image already copied): Edit · Save · Pin · Close.</summary>
public sealed class QuickCard : Window
{
    private const int Seconds = 6;
    private static QuickCard? _current;

    private readonly BitmapSource _image;
    private readonly Int32Rect _screenRect;
    private readonly HistoryEntry? _entry;
    private readonly DispatcherTimer _timer;

    public QuickCard(BitmapSource image, Int32Rect screenRect, HistoryEntry? entry, bool copied)
    {
        _current?.Close();
        _current = this;
        _image = image;
        _screenRect = screenRect;
        _entry = entry;

        Title = "SnapMark";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        Left = -32000; Top = -32000;
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        Opacity = 0;

        var thumb = new Image { Source = image, Stretch = Stretch.Uniform, MaxWidth = 280, MaxHeight = 170, Cursor = Cursors.Hand, ToolTip = Tr.OpenInEditor };
        RenderOptions.SetBitmapScalingMode(thumb, BitmapScalingMode.HighQuality);
        thumb.MouseLeftButtonUp += (_, _) => Edit();
        var thumbHost = new Border { CornerRadius = new CornerRadius(4), ClipToBounds = true, Child = thumb, Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x1A)) };

        var status = new TextBlock
        {
            Text = copied ? Tr.CopiedToClipboard : Tr.Captured,
            Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xB8, 0xB8)), FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(MakeButton(Tr.Edit, "M4,20 L5,15.5 L16,4.5 L19.5,8 L8.5,19 Z", Edit));
        buttons.Children.Add(MakeButton(Tr.Save, "M12,3.5 L12,15 M7.5,10.5 L12,15 L16.5,10.5 M4.5,15.5 L4.5,19.5 L19.5,19.5 L19.5,15.5", Save));
        buttons.Children.Add(MakeButton(Tr.PinToScreen, "M9,4 L15,4 M10,4 L10,10 L7,13 L17,13 L14,10 L14,4 M12,13 L12,20", Pin));
        buttons.Children.Add(MakeButton(Tr.Close, "M6,6 L18,18 M18,6 L6,18", Close));
        var bar = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(buttons, Dock.Right);
        bar.Children.Add(buttons);
        bar.Children.Add(status);

        var stack = new StackPanel();
        stack.Children.Add(thumbHost);
        stack.Children.Add(bar);

        Content = new Border
        {
            Margin = new Thickness(16),
            Padding = new Thickness(8),
            MinWidth = 220,
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x2C)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x20, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Opacity = 0.35, Color = Colors.Black },
            Child = stack,
        };

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Seconds) };
        _timer.Tick += (_, _) => FadeOut();
        MouseEnter += (_, _) => { _timer.Stop(); BeginAnimation(OpacityProperty, null); Opacity = 1; };
        MouseLeave += (_, _) => _timer.Start();
        Loaded += (_, _) => { PlaceBottomRight(); FadeIn(); _timer.Start(); };
        Closed += (_, _) => { if (_current == this) _current = null; };
    }

    private Button MakeButton(string tip, string data, Action act)
    {
        var b = new Button
        {
            Style = (Style)Application.Current.FindResource("IconButton"),
            ToolTip = tip, Height = 30, MinWidth = 30, Padding = new Thickness(6, 0, 6, 0),
            Content = new GlyphIcon { Data = Geometry.Parse(data), Width = 16, Height = 16 },
        };
        b.Click += (_, _) => act();
        return b;
    }

    private void PlaceBottomRight()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        Native.GetWindowRect(hwnd, out var r);
        var center = new System.Drawing.Point(_screenRect.X + _screenRect.Width / 2, _screenRect.Y + _screenRect.Height / 2);
        var wa = System.Windows.Forms.Screen.FromPoint(center).WorkingArea;
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, wa.Right - w, wa.Bottom - h, w, h, Native.SWP_NOACTIVATE);
    }

    private void FadeIn() =>
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(167)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

    private void FadeOut()
    {
        _timer.Stop();
        var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(167));
        a.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, a);
    }

    private void Edit()
    {
        App.Current.OpenEditor(_image, _screenRect, _entry, null, maximize: true);
        Close();
    }

    private void Save()
    {
        _timer.Stop();
        Output.SaveWithDialog(null, _image);
        Close();
    }

    private void Pin()
    {
        new PinWindow(_image, _screenRect).Show();
        Close();
    }
}
