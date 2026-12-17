using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using SnapMark.Core;

namespace SnapMark.UI;

/// <summary>
/// Start content shown centred in an empty editor: drop zone, new capture / open / paste / beautify text,
/// recent captures and links to history and settings.
/// </summary>
public sealed class StartPanel : ScrollViewer
{
    private readonly Button _paste;
    private readonly Rectangle _dropOutline;
    private readonly Border _drop;
    private readonly UniformGrid _recent = new() { Columns = 4, Margin = new Thickness(-5, 0, -5, 0) };
    private readonly TextBlock _viewAll = new() { FontSize = 12.5 };
    private readonly FrameworkElement _recentBlock;

    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A));
    private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));

    public StartPanel(Action capture, Action open, Action paste, Action beautifyText)
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Focusable = false;

        var root = new StackPanel { Margin = new Thickness(28, 24, 28, 24), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

        // Header
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        header.Children.Add(new Image
        {
            Source = BitmapDecoder.Create(new Uri("pack://application:,,,/SnapMark;component/Assets/snapmark.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
                .Frames.OrderBy(f => Math.Abs(f.PixelWidth - 72)).First(),
            Width = 36, Height = 36, Margin = new Thickness(0, 0, 12, 0),
        });
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = "SnapMark", FontSize = 20, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI") });
        titles.Children.Add(new TextBlock { Text = Tr.HomeSubtitle, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = Muted });
        header.Children.Add(titles);
        root.Children.Add(header);

        // Drop zone
        var dropContent = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        dropContent.Children.Add(new GlyphIcon
        {
            Width = 40, Height = 40, Foreground = Muted, HorizontalAlignment = HorizontalAlignment.Center,
            Data = Geometry.Parse("M3,5 L21,5 L21,19 L3,19 Z M3,16 L8.5,10.5 L13,15 L16,12 L21,17 M15.5,8.5 A1.5,1.5 0 1 1 15.49,8.5"),
        });
        dropContent.Children.Add(new TextBlock { Text = Tr.DropAnImageHere, FontSize = 15, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 2) });
        dropContent.Children.Add(new TextBlock { Text = "PNG · JPG · BMP · GIF · WEBP · TIFF", FontSize = 12, Foreground = Muted, HorizontalAlignment = HorizontalAlignment.Center });
        _dropOutline = new Rectangle
        {
            Stroke = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), StrokeThickness = 1.5,
            StrokeDashArray = new DoubleCollection { 6, 4 }, RadiusX = 8, RadiusY = 8, IsHitTestVisible = false,
        };
        var dropGrid = new Grid();
        dropGrid.Children.Add(dropContent);
        dropGrid.Children.Add(_dropOutline);
        _drop = new Border
        {
            Height = 180, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x26)),
            Child = dropGrid, Cursor = Cursors.Hand, ToolTip = Tr.ClickToBrowse,
        };
        _drop.MouseLeftButtonUp += (_, _) => open();
        _drop.MouseEnter += (_, _) => { _hover = true; UpdateDropLook(); };
        _drop.MouseLeave += (_, _) => { _hover = false; UpdateDropLook(); };
        root.Children.Add(_drop);

        // Actions
        var actions = new UniformGrid { Columns = 4, Margin = new Thickness(-4, 14, -4, 0) };
        actions.Children.Add(ActionButton(Tr.NewCapture, App.Settings.Hotkey.ToString(), "M7,2 L7,17 L22,17 M2,7 L17,7 L17,22", true, capture));
        actions.Children.Add(ActionButton(Tr.OpenImage, "Ctrl+O", "M3,6 L9,6 L11,8 L21,8 L21,19 L3,19 Z", false, open));
        _paste = ActionButton(Tr.PasteImage, "Ctrl+V", "M9,4 L15,4 L15,7 L9,7 Z M7,5.5 L5,5.5 L5,21 L19,21 L19,5.5 L17,5.5", false, paste);
        actions.Children.Add(_paste);
        actions.Children.Add(ActionButton(Tr.BeautifyText, "Ctrl+T", "M8,7 L3,12 L8,17 M16,7 L21,12 L16,17 M13.5,4.5 L10.5,19.5", false, beautifyText));
        root.Children.Add(actions);

        // Recent captures
        var recentBlock = new StackPanel { Margin = new Thickness(0, 22, 0, 0) };
        var recentHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var viewAll = new Button { Style = (Style)FindResource("IconButton"), Content = _viewAll, Height = 26, Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(0, 0, -8, 0) };
        viewAll.Click += (_, _) => App.Current.ShowHistory();
        DockPanel.SetDock(viewAll, Dock.Right);
        recentHeader.Children.Add(viewAll);
        recentHeader.Children.Add(new TextBlock { Text = Tr.RecentCaptures, FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        recentBlock.Children.Add(recentHeader);
        recentBlock.Children.Add(_recent);
        _recentBlock = recentBlock;
        root.Children.Add(recentBlock);

        // Footer
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        footer.Children.Add(LinkButton(Tr.History, () => App.Current.ShowHistory()));
        footer.Children.Add(LinkButton(Tr.Settings, () => App.Current.ShowSettings()));
        var bottom = new DockPanel { Margin = new Thickness(0, 18, 0, 0) };
        bottom.Children.Add(new LanguagePicker { HorizontalAlignment = HorizontalAlignment.Left });
        bottom.Children.Add(footer);
        root.Children.Add(bottom);

        Content = root;

        // Drop highlight only; the window handles the drop itself.
        AllowDrop = true;
        DragEnter += (_, e) => SetDropHighlight(IsImage(e.Data));
        DragOver += (_, e) => SetDropHighlight(IsImage(e.Data));
        DragLeave += (_, _) => SetDropHighlight(false);
        Drop += (_, _) => SetDropHighlight(false);
        IsVisibleChanged += (_, _) => { if (!IsVisible) { _hover = _dragging = false; UpdateDropLook(); } };
    }

    private static bool IsImage(IDataObject d) =>
        d.GetDataPresent(DataFormats.FileDrop) || d.GetDataPresent(DataFormats.Bitmap) || d.GetDataPresent("PNG");

    private Button ActionButton(string title, string hint, string icon, bool primary, Action act)
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        line.Children.Add(new GlyphIcon { Data = Geometry.Parse(icon), Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0) });
        line.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold });
        stack.Children.Add(line);
        stack.Children.Add(new TextBlock { Text = hint, FontSize = 11.5, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) });
        var b = new Button
        {
            Style = (Style)FindResource(primary ? "PrimaryButton" : "GhostButton"),
            Content = stack, Margin = new Thickness(4), Padding = new Thickness(5, 10, 5, 10), Focusable = false,
        };
        b.Click += (_, _) => act();
        return b;
    }

    private Button LinkButton(string text, Action act)
    {
        var b = new Button { Style = (Style)FindResource("IconButton"), Content = new TextBlock { Text = text, FontSize = 12.5 }, Padding = new Thickness(10, 0, 10, 0), Height = 30 };
        b.Click += (_, _) => act();
        return b;
    }

    /// <summary>Updates the paste button and the recent captures (call when the window is activated).</summary>
    public void Refresh()
    {
        _paste.IsEnabled = ImageTools.ClipboardHasImage();

        _recent.Children.Clear();
        var all = HistoryStore.List().ToList();
        var entries = all.Take(4).ToList();
        _recentBlock.Visibility = entries.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        _viewAll.Text = Tr.Spanish ? $"Ver todas ({all.Count})  →" : $"View all ({all.Count})  →";
        foreach (var e in entries)
        {
            BitmapSource src;
            // From the full capture (the stored thumbnail is too small for these cards and looks soft).
            try { src = HistoryStore.LoadBitmap(File.Exists(e.ImagePath) ? e.ImagePath : e.ThumbPath, 420); } catch { continue; }
            _recent.Children.Add(RecentTile(e, src));
        }
    }

    /// <summary>Rounded thumbnail card with the time on a dark gradient; lifts slightly with a blue edge on hover.</summary>
    private FrameworkElement RecentTile(HistoryEntry entry, BitmapSource src)
    {
        const double H = 112, R = 8;
        var img = new Image { Source = src, Stretch = Stretch.UniformToFill, VerticalAlignment = VerticalAlignment.Top, Height = H };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        var shade = new Border
        {
            Height = 44, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false,
            Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0xC0, 0, 0, 0), 90),
        };
        var time = new TextBlock
        {
            Text = Friendly(entry.Time), FontSize = 11.5, Foreground = Brushes.White, Margin = new Thickness(9, 0, 9, 7),
            VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false,
        };
        var content = new Grid { Height = H, Background = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x26)) };
        content.Children.Add(img);
        content.Children.Add(shade);
        content.Children.Add(time);
        content.SizeChanged += (_, _) => content.Clip = new RectangleGeometry(new Rect(0, 0, content.ActualWidth, content.ActualHeight), R, R);

        var idle = new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255));
        var frame = new Border { CornerRadius = new CornerRadius(R + 1), BorderThickness = new Thickness(1.5), BorderBrush = idle, Child = content };
        var scale = new ScaleTransform(1, 1);
        var tile = new Border
        {
            Margin = new Thickness(5), Cursor = Cursors.Hand, Child = frame, ToolTip = Tr.Spanish ? $"{entry.Time:g} · clic para abrir" : $"{entry.Time:g} · click to open",
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = scale,
        };
        void Grow(double to)
        {
            var d = TimeSpan.FromMilliseconds(150);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(to, d) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(to, d) { EasingFunction = ease });
        }
        tile.MouseEnter += (_, _) => { frame.BorderBrush = Accent; Grow(1.04); };
        tile.MouseLeave += (_, _) => { frame.BorderBrush = idle; Grow(1); };
        tile.MouseLeftButtonUp += (_, _) =>
        {
            if (HistoryStore.Load(entry) is { } l) App.Current.OpenEditor(l.Image, l.ScreenRect, entry, l.Annotations, maximize: true);
        };
        return tile;
    }

    private static string Friendly(DateTime t)
    {
        var day = t.Date;
        if (day == DateTime.Today) return Tr.Spanish ? $"Hoy · {t:HH:mm}" : $"Today · {t:HH:mm}";
        if (day == DateTime.Today.AddDays(-1)) return Tr.Spanish ? $"Ayer · {t:HH:mm}" : $"Yesterday · {t:HH:mm}";
        return $"{t.ToString("d MMM", System.Globalization.CultureInfo.GetCultureInfo(Tr.Spanish ? "es-ES" : "en-GB"))} · {t:HH:mm}";
    }

    private bool _hover, _dragging, _marching;

    private void SetDropHighlight(bool on)
    {
        _dragging = on;
        UpdateDropLook();
    }

    /// <summary>Hover or an image dragged over: blue dashed border that marches clockwise; dragging also tints the zone.</summary>
    private void UpdateDropLook()
    {
        bool active = _hover || _dragging;
        _dropOutline.Stroke = active ? Accent : new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255));
        _drop.Background = new SolidColorBrush(_dragging ? Color.FromRgb(0x23, 0x2D, 0x3F) : _hover ? Color.FromRgb(0x29, 0x29, 0x29) : Color.FromRgb(0x26, 0x26, 0x26));
        if (active == _marching) return;
        _marching = active;
        // The dash pattern (6 + 4) is in stroke-thickness units: shifting the offset by −10 per cycle moves the
        // dashes one full period forward along the outline, which runs clockwise.
        _dropOutline.BeginAnimation(Shape.StrokeDashOffsetProperty,
            active ? new DoubleAnimation(0, -10, TimeSpan.FromSeconds(0.7)) { RepeatBehavior = RepeatBehavior.Forever } : null);
    }
}
