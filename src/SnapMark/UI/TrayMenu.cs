using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using SnapMark.Core;

namespace SnapMark.UI;

/// <summary>
/// The tray icon's right-click menu, drawn in the app's own style (dark, rounded, icons, shortcuts on the right)
/// instead of the system one. Opens next to the cursor and closes when it loses focus, on Esc or after a choice.
/// </summary>
public sealed class TrayMenu : Window
{
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A));
    private static readonly Brush HoverBg = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
    private static readonly Brush Danger = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
    private static TrayMenu? _open;

    private readonly StackPanel _items = new();
    private readonly TranslateTransform _slide = new(0, 6);
    private bool _closing;

    public static void ShowAtCursor()
    {
        _open?.Close();
        _open = new TrayMenu();
        _open.Closed += (_, _) => _open = null;
        _open.Show();
    }

    private TrayMenu()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = (FontFamily)FindResource("UiFont");
        Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xE8, 0xE8));
        UseLayoutRounding = true;
        Left = -32000; Top = -32000; // placed in physical pixels once it has a size
        Opacity = 0;

        var s = App.Settings;
        Header();
        if (App.Current.Available is { } update)
            Item($"{Tr.UpdateAvailable} {update.Version}", "M12,3 L12,16 M6,10 L12,16 L18,10 M4,20 L20,20", null, App.Current.ShowUpdates, bold: true);
        Item(Tr.OpenSnapMark, "M3,5 L21,5 L21,19 L3,19 Z M3,9 L21,9", null, () => App.Current.ShowHome(), bold: true);
        Item(Tr.PasteFromClipboard, "M9,5 L5,5 L5,21 L19,21 L19,5 L15,5 M9,3 L15,3 L15,7 L9,7 Z", null, () => App.Current.OpenFromClipboard());
        Item(Tr.OpenImage, "M3,6 L9,6 L11,8 L21,8 L21,19 L3,19 Z", null, () => App.Current.OpenImageDialog(null));
        Item(Tr.BeautifyTextLabel, "M8,7 L3,12 L8,17 M16,7 L21,12 L16,17 M13.5,4.5 L10.5,19.5", null, () => App.Current.ShowTextBeautify());
        Separator();
        Item(Tr.Capture, "M7,2 L7,17 L22,17 M2,7 L17,7 L17,22", s.Hotkey.ToString(), () => App.Current.StartCapture(true));
        Item(Tr.RepeatLastRegion, "M4,12 A8,8 0 1 1 6.3,17.7 M4,19 L4,12 L11,12", s.RepeatHotkey.ToString(), () => App.Current.RepeatLastRegion());
        DelayRow();
        Separator();
        Item(Tr.HistoryLabel, "M12,4 A8,8 0 1 1 11.99,4 M12,8 L12,12 L15,14", null, () => App.Current.ShowHistory());
        Item(Tr.SettingsLabel, "M12,9 A3,3 0 1 1 11.99,9 M12,2.5 L12,5 M12,19 L12,21.5 M2.5,12 L5,12 M19,12 L21.5,12 M5.3,5.3 L7.1,7.1 M16.9,16.9 L18.7,18.7 M5.3,18.7 L7.1,16.9 M16.9,7.1 L18.7,5.3", null, () => App.Current.ShowSettings());
        Separator();
        Item(Tr.Exit, "M12,3 L12,11 M7,6 A7.5,7.5 0 1 0 17,6", null, () => App.Current.ExitApp(), danger: true);

        Content = new Border
        {
            Margin = new Thickness(14), // room for the shadow
            Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(6), MinWidth = 300,
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Direction = 270, Opacity = 0.5, Color = Colors.Black },
            RenderTransform = _slide,
            Child = _items,
        };

        SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
        ContentRendered += (_, _) => PlaceAndShow();
        Deactivated += (_, _) => FadeClose();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) FadeClose(); };
    }

    // ───────────────────────────── Rows ─────────────────────────────

    private void Header()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(10, 7, 10, 3) };
        row.Children.Add(new Image
        {
            Source = BitmapDecoder.Create(new Uri("pack://application:,,,/SnapMark;component/Assets/snapmark.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
                .Frames.OrderBy(f => Math.Abs(f.PixelWidth - 32)).First(),
            Width = 18, Height = 18, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center,
        });
        row.Children.Add(new TextBlock { Text = "SnapMark", FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        _items.Children.Add(row);
        Separator();
    }

    private void Separator() =>
        _items.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(8, 5, 8, 5) });

    private Border Row(string icon, UIElement middle, UIElement? right, bool danger)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var glyph = new GlyphIcon { Width = 16, Height = 16, Data = Geometry.Parse(icon), Foreground = danger ? Danger : Muted, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(glyph);
        Grid.SetColumn(middle, 1);
        grid.Children.Add(middle);
        if (right != null) { Grid.SetColumn(right, 2); grid.Children.Add(right); }
        var bd = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(9, 7, 10, 7), Background = Brushes.Transparent, Child = grid, Cursor = Cursors.Hand };
        bd.MouseEnter += (_, _) => { bd.Background = HoverBg; if (!danger) glyph.Foreground = Brushes.White; };
        bd.MouseLeave += (_, _) => { bd.Background = Brushes.Transparent; glyph.Foreground = danger ? Danger : Muted; };
        return bd;
    }

    private void Item(string text, string icon, string? shortcut, Action act, bool bold = false, bool danger = false)
    {
        var label = new TextBlock
        {
            Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = danger ? Danger : Foreground,
        };
        TextBlock? keys = shortcut == null ? null : new TextBlock { Text = shortcut, FontSize = 11.5, Foreground = Muted, Margin = new Thickness(24, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var row = Row(icon, label, keys, danger);
        row.MouseLeftButtonUp += (_, _) => Choose(act);
        _items.Children.Add(row);
    }

    /// <summary>"Capture with delay" with the three delays as pills on the same row (no submenu).</summary>
    private void DelayRow()
    {
        var pills = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var sec in new[] { 3, 5, 10 })
        {
            var t = new TextBlock { Text = $"{sec} s", FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center };
            var pill = new Border
            {
                Child = t, MinWidth = 38, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(4, 0, 0, 0), CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
                ToolTip = Tr.Spanish ? $"Capturar en {sec} segundos" : $"Capture in {sec} seconds",
            };
            int s = sec;
            pill.MouseEnter += (_, _) => { pill.Background = (Brush)FindResource("Accent"); t.Foreground = Brushes.White; };
            pill.MouseLeave += (_, _) => { pill.Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)); t.ClearValue(TextBlock.ForegroundProperty); };
            pill.MouseLeftButtonUp += (_, e) => { e.Handled = true; Choose(() => App.Current.StartDelayedCapture(s)); };
            pills.Children.Add(pill);
        }
        var label = new TextBlock { Text = Tr.CaptureWithDelay, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        var row = Row("M12,5 A8,8 0 1 1 11.99,5 M12,9 L12,13 L14.5,14.5 M10,2.5 L14,2.5", label, pills, false);
        row.Cursor = Cursors.Arrow;
        _items.Children.Add(row);
    }

    private void Choose(Action act)
    {
        // Close first so the menu is gone before a capture grabs the screen.
        _closing = true;
        Close();
        act();
    }

    // ───────────────────────────── Placement & animation ─────────────────────────────

    /// <summary>Above-left of the cursor (like system tray menus), kept inside the monitor's work area, in physical px.</summary>
    private void PlaceAndShow()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        Native.GetCursorPos(out var c);
        Native.GetWindowRect(hwnd, out var r);
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        var wa = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)).WorkingArea;
        int x = c.X - w + 14, y = c.Y - h + 14;                   // 14 = shadow margin
        if (y < wa.Top) y = c.Y - 14;                           // no room above: open below the cursor
        x = Math.Clamp(x, wa.Left - 14, wa.Right - w + 14);
        y = Math.Clamp(y, wa.Top - 14, wa.Bottom - h + 14);
        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, x, y, 0, 0, 0x0001 /*NOSIZE*/ | Native.SWP_SHOWWINDOW);
        Native.ForceForeground(hwnd);
        Activate();

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease });
        _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
    }

    private void FadeClose()
    {
        if (_closing) return;
        _closing = true;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(90));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
    }
}
