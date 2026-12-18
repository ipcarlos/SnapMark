using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using System.Threading.Tasks;
using SnapMark.Core;
using SnapMark.Overlay;
using SnapMark.UI;
using System.Windows.Media.Effects;
using System.Windows.Controls.Primitives;

namespace SnapMark.Editor;

public partial class EditorWindow : Window
{
    private static ToolKind _lastTool = ToolKind.Arrow;

    private readonly AppSettings _settings = App.Settings;
    private readonly Dictionary<ToolKind, RadioButton> _toolButtons;
    private TextBox? _textBox;
    private Effect? _defaultShadow;
    private bool _imageChanged;
    private bool _autoFit = true;
    private Int32Rect? _screenRect;
    private HistoryEntry? _entry;
    private StartPanel _start;
    private static string EditorHint => Tr.EditorHint;
    private static string RefineHint => Tr.RefineHint;
    private static string EmptyHint => Tr.HomeHint;

    /// <summary>Opens without an image: the start content is shown and only image-independent actions are enabled.</summary>
    public EditorWindow() : this(null) { }

    public EditorWindow(BitmapSource? image, Int32Rect? screenRect = null, HistoryEntry? entry = null, List<Annotation>? annotations = null)
    {
        InitializeComponent();

        _toolButtons = new()
        {
            [ToolKind.Select] = ToolSelect, [ToolKind.Arrow] = ToolArrow, [ToolKind.CurvedArrow] = ToolCurvedArrow,
            [ToolKind.Line] = ToolLine, [ToolKind.Rectangle] = ToolRectangle, [ToolKind.Ellipse] = ToolEllipse,
            [ToolKind.Pen] = ToolPen, [ToolKind.Highlighter] = ToolHighlighter, [ToolKind.Text] = ToolText, [ToolKind.Step] = ToolStep,
            [ToolKind.Blur] = ToolBlur, [ToolKind.Pixelate] = ToolPixelate, [ToolKind.Spotlight] = ToolSpotlight, [ToolKind.Crop] = ToolCrop,
        };

        Surface.CurrentColor = ParseColor(_settings.Color);
        Surface.CurrentStroke = _settings.StrokeWidth;
        Surface.CurrentOutline = 0; // the border always starts off
        Surface.CurrentOutlineColor = ParseColor(_settings.OutlineColor);
        Surface.CurrentFontSize = _settings.FontSize;
        Surface.BlurStrength = _settings.BlurStrength;
        Surface.PixelateStrength = _settings.PixelateStrength;
        Surface.SpotlightStrength = _settings.SpotlightStrength;
        _defaultShadow = Shadow.Effect;

        PreviewMouseLeftButtonDown += (_, _) => Surface.EndStyleStep();
        Surface.SelectionChanged += OnSelectionChanged;
        Surface.HistoryChanged += UpdateHistoryButtons;
        Surface.TextEditRequested += BeginTextEdit;
        Surface.ImageChanged += OnImageChanged;
        Surface.CropChanged += OnCropChanged;
        BrushLayer.StrokeCompleted += OnRefineStroke;
        BrushLayer.Picked += PickObject;

        Picker.SetColor(Surface.CurrentColor, false);
        Picker.ColorChanged += c =>
        {
            Surface.ApplyColor(c);
            if (_textBox != null) { _textBox.Foreground = new SolidColorBrush(c); _textBox.CaretBrush = _textBox.Foreground; }
            _settings.Color = c.ToString();
            UpdateStyleUi();
        };
        Picker.ColorPreview += PreviewColor;
        BuildColorHeader();
        foreach (Border panel in FloatLayer.Children)
        {
            panel.SizeChanged += (_, _) => ClampFloat(panel);
            FloatLayer.SizeChanged += (_, _) => ClampFloat(panel);
            panel.PreviewMouseDown += (_, _) => BringPanelForward(panel);
        }
        BuildBeautyPanel();

        StartPanel CreateHome() => new StartPanel(
            capture: () => App.Current.StartCapture(false, this),
            open: () => App.Current.OpenImageDialog(this),
            paste: () => App.Current.OpenFromClipboard(),
            beautifyText: () => App.Current.ShowTextBeautify());
        StartHost.Child = _start = CreateHome();
        Languages.OnChange(this, () =>
        {
            StartHost.Child = _start = CreateHome();
            if (IsEmpty) _start.Refresh();
            else UpdateImageInfo();
            HintText.Text = IsEmpty ? EmptyHint : EditorHint;
            RefreshUpdateOffer();
            if (_refining)
            {
                HintText.Text = BrushLayer.Pick ? (_pickFocus ? Tr.ClickToSetFocusEsc : Tr.ObjectPreviewHint) : RefineHint;
                ObjectButton.Content = BrushLayer.Pick ? Tr.UseBrush : Tr.SelectObject;
                NextMask.Content = $"{Tr.Next} · {_choice+1}/3";
            }
            UpdateStyleUi();
            BuildBeautyPanel();
            if (BgFloat.IsVisible) BuildBgPanel(null);
            BuildColorHeader();
            if (OutlineFloat.IsVisible) BuildOutlinePanel();
        });

        if (image != null)
        {
            InitialSize(image);
            LoadImage(image, screenRect, entry, annotations);
        }
        else
        {
            Width = 1180;
            Height = 720;
            SetEmptyState(true);
        }

        SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
        Loaded += (_, _) => { FitZoom(); Surface.Focus(); };
        Activated += (_, _) => { if (IsEmpty) _start.Refresh(); };
        SizeChanged += (_, _) => { if (_autoFit) FitZoom(); };
        DpiChanged += (_, _) => { if (_autoFit) FitZoom(); else SetZoom(ZoomTransform.ScaleX); };
        Closing += (_, _) =>
        {
            _bgDownload?.Cancel();
            CommitText();
            _settings.Save();
            if (_entry != null && Surface.IsDirty)
                HistoryStore.SaveAnnotations(_entry, Surface.Items, Surface.Export(), _imageChanged ? Surface.Image : null);
        };

        SelectTool(_lastTool);
        UpdateStyleUi();
        UpdateHistoryButtons();
    }

    // ───────────────────────────── Image / empty state ─────────────────────────────

    /// <summary>Only on the home screen: with an image open the toolbar is full and the install would have to wait.</summary>
    internal void RefreshUpdateOffer()
    {
        var app = App.Current;
        var offer = app.Checking || app.CheckFailed ? null : app.Available;
        UpdateButton.Visibility = offer != null && IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        UpdateButton.ToolTip = offer == null ? null : $"{Tr.DownloadInstall} · v{offer.Version}";
    }

    private void Update_Click(object sender, RoutedEventArgs e) => App.Current.InstallUpdate();

    public bool IsEmpty => Surface.Image == null;

    /// <summary>Puts an image in this window (used once, when the window was opened empty).</summary>
    public void LoadImage(BitmapSource image, Int32Rect? screenRect, HistoryEntry? entry, List<Annotation>? annotations)
    {
        _screenRect = screenRect;
        _entry = entry;
        Surface.SetImage(image);
        if (annotations != null) Surface.LoadAnnotations(annotations);
        // Beautify on: every new image starts with the background that stands out best against it.
        if (_settings.Beautify) _settings.BeautyBackground = Beautify.BestFor(image);
        SetEmptyState(false);
        UpdateImageInfo();
        ApplyBeautyPreview();
        UpdateHistoryButtons();
        _autoFit = true;
        if (IsLoaded) Dispatcher.BeginInvoke(() => { FitZoom(); Surface.Focus(); }, System.Windows.Threading.DispatcherPriority.Loaded);
        AnimateAppear();
    }

    /// <summary>The image fades in and settles from 97 % to full size (when it is pasted, opened, captured or dropped).</summary>
    private void AnimateAppear()
    {
        Stage.Opacity = 0;
        void Run()
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var d = TimeSpan.FromMilliseconds(320);
            Stage.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, d) { EasingFunction = ease });
            StageAppear.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.97, 1, d) { EasingFunction = ease });
            StageAppear.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.97, 1, d) { EasingFunction = ease });
        }
        // Wait until the window is on screen and the zoom is fitted, so the animation is actually seen.
        if (IsLoaded) Dispatcher.BeginInvoke(Run, System.Windows.Threading.DispatcherPriority.Loaded);
        else
        {
            RoutedEventHandler? h = null;
            h = (_, _) => { Loaded -= h; Dispatcher.BeginInvoke(Run, System.Windows.Threading.DispatcherPriority.Loaded); };
            Loaded += h;
        }
    }

    private void SetEmptyState(bool empty)
    {
        StartHost.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        Scroller.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        ToolsPanel.IsEnabled = !empty;
        ToolsPanel.Opacity = empty ? 0.35 : 1;
        foreach (var b in new UIElement[] { OcrButton, PinButton, BgButton, BeautyButton, ImgurButton, SaveButton, CopyButton }) b.IsEnabled = !empty;
        HintText.Text = empty ? EmptyHint : EditorHint;
        if (empty)
        {
            Title = App.AppTitle;
            SizeText.Text = "";
            ZoomText.Text = "";
            _start.Refresh();
        }
        RefreshUpdateOffer();
        UpdateHistoryButtons();
    }

    // ───────────────────────────── Layout & zoom ─────────────────────────────

    private void InitialSize(BitmapSource img)
    {
        double scale = Native.CursorMonitorScale(out var cursor);
        var wa = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(cursor.X, cursor.Y)).WorkingArea;
        double maxW = Math.Max(640, wa.Width / scale * 0.92), maxH = Math.Max(380, wa.Height / scale * 0.92);
        // Wide enough for the whole toolbar (tools + style sliders + actions) even for small images.
        Width = Math.Clamp(img.PixelWidth / scale + 48 + 18, Math.Min(1400, maxW), maxW);
        Height = Math.Clamp(img.PixelHeight / scale + 48 + 47 + 26 + 40, Math.Min(460, maxH), maxH);
    }

    private double NaturalZoom => 1.0 / VisualTreeHelper.GetDpi(this).DpiScaleX;

    private void SetZoom(double z)
    {
        z = Math.Clamp(z, 0.05, 16);
        ZoomTransform.ScaleX = ZoomTransform.ScaleY = z;
        Surface.Zoom = z;
        BusyScale.ScaleX = BusyScale.ScaleY = 1 / z;
        UpdateBrushSize();
        ZoomText.Text = $"{Math.Round(z / NaturalZoom * 100)}%";
    }

    private void FitZoom()
    {
        if (Surface.Image == null || Scroller.ActualWidth <= 0) return;
        double aw = Scroller.ActualWidth - 48 - 2, ah = Scroller.ActualHeight - 48 - 2;
        double pad = _settings.Beautify ? Math.Round(_settings.BeautyPadding) * 2 : 0;
        double z = Math.Min(NaturalZoom, Math.Min(aw / (Surface.Image.PixelWidth + pad), ah / (Surface.Image.PixelHeight + pad)));
        SetZoom(Math.Max(z, 0.05));
        _autoFit = true;
    }

    private void Scroller_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
        _autoFit = false;
        SetZoom(ZoomTransform.ScaleX * (e.Delta > 0 ? 1.15 : 1 / 1.15));
        e.Handled = true;
    }

    // ───────────────────────────── Tools & style ─────────────────────────────

    private void SelectTool(ToolKind tool)
    {
        _toolButtons[tool].IsChecked = true;
    }

    private void Tool_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string tag } || !Enum.TryParse(tag, out ToolKind tool)) return;
        if (_refining) EndRefine();
        CommitText();
        if (Surface.Tool == ToolKind.Crop && tool != ToolKind.Crop) Surface.CancelCrop();
        Surface.Tool = tool;
        if (tool != ToolKind.Crop) _lastTool = tool;
        if (tool != ToolKind.Select && Surface.Selected != null) Surface.Select(null);
        if (tool == ToolKind.Crop) Surface.BeginCrop();
        UpdateStyleUi();
    }

    private void OnSelectionChanged()
    {
        // Each control shows the value of the last selected item it applies to.
        var sel = Surface.Selection;
        if (sel.LastOrDefault(i => i.HasColor) is { } colored) { Surface.CurrentColor = colored.Color; Picker.SetColor(colored.Color, false); }
        if (sel.LastOrDefault(i => i.HasStroke) is { } stroked) Surface.CurrentStroke = stroked.Stroke;
        if (sel.LastOrDefault(i => i.HasFontSize) is { } sized) Surface.CurrentFontSize = sized.FontSize;
        UpdateStyleUi();
        // The floating Border panel follows the selection (or the defaults for new items).
        if (OutlineFloat.Visibility == Visibility.Visible && OutlineFloat.Opacity > 0.5) BuildOutlinePanel();
    }

    private void UpdateStyleUi()
    {
        ColorSwatch.Background = new SolidColorBrush(Surface.CurrentColor);
        _syncingSlider = true;
        StrokeSlider.Value = Surface.CurrentStroke;
        StrokeText.Text = $"{Math.Round(Surface.CurrentStroke)} px";
        StrokePreview.Height = Math.Clamp(Surface.CurrentStroke, 1, 10);
        FontSizeSlider.Value = Surface.CurrentFontSize;
        FontSizeText.Text = $"{Math.Round(Surface.CurrentFontSize)} px";
        _syncingSlider = false;

        var sel = Surface.Selection;
        bool any = sel.Count > 0;
        var tool = Surface.Tool;
        // Contextual property bar: only show the settings that apply to the active tool / selection.
        bool showColor = any ? sel.Any(i => i.HasColor) : tool is not (ToolKind.Blur or ToolKind.Pixelate or ToolKind.Spotlight or ToolKind.Crop);
        bool showStroke = any ? sel.Any(i => i.HasStroke) : tool is not (ToolKind.Text or ToolKind.Step or ToolKind.Blur or ToolKind.Pixelate or ToolKind.Spotlight or ToolKind.Crop);
        bool showFont = any ? sel.Any(i => i.HasFontSize) : tool is ToolKind.Text or ToolKind.Step or ToolKind.Select;
        if (_textBox != null) { showColor = true; showStroke = false; showFont = true; }
        ColorButton.Visibility = showColor ? Visibility.Visible : Visibility.Collapsed;
        if (!showColor || _refining) HideColorPanel();
        StrokePanel.Visibility = showStroke ? Visibility.Visible : Visibility.Collapsed;
        bool showOutline = _textBox != null || (any ? sel.Any(i => i.HasOutline)
            : tool is ToolKind.Arrow or ToolKind.CurvedArrow or ToolKind.Line or ToolKind.Rectangle or ToolKind.Ellipse or ToolKind.Pen or ToolKind.Text or ToolKind.Step);
        OutlineButton.Visibility = showOutline ? Visibility.Visible : Visibility.Collapsed;
        if (!showOutline) HideOutlinePanel();
        UpdateOutlineButton();
        FontSizePanel.Visibility = showFont ? Visibility.Visible : Visibility.Collapsed;
        CropPanel.Visibility = tool == ToolKind.Crop ? Visibility.Visible : Visibility.Collapsed;
        RefinePanel.Visibility = _refining ? Visibility.Visible : Visibility.Collapsed;
        // While refining, the drawing tools make room for the refine bar.
        foreach (UIElement child in ToolsPanel.Children)
            if (child is RadioButton or System.Windows.Shapes.Rectangle) child.Visibility = _refining ? Visibility.Collapsed : Visibility.Visible;
        // …and so do the actions that don't apply to refining (undo / redo stay).
        for (int i = 0; i < ActionsPanel.Children.Count; i++)
        {
            var child = ActionsPanel.Children[i];
            // Only RefreshUpdateOffer controls the update button.
            if (child == UndoButton || child == RedoButton || child == UpdateButton) continue;
            child.Visibility = _refining ? Visibility.Collapsed : Visibility.Visible;
        }
        if (!IsEmpty && !_refining) HintText.Text = EditorHint;
        else if (_refining && !BrushLayer.Pick) HintText.Text = RefineHint;
        if (_refining)
        {
            ColorButton.Visibility = StrokePanel.Visibility = OutlineButton.Visibility = FontSizePanel.Visibility = CropPanel.Visibility = EffectPanel.Visibility = Visibility.Collapsed;
            return;
        }

        bool showEffect = _textBox == null && (any ? sel.Any(i => i.HasStrength) : tool is ToolKind.Blur or ToolKind.Pixelate or ToolKind.Spotlight);
        EffectPanel.Visibility = showEffect ? Visibility.Visible : Visibility.Collapsed;
        if (showEffect)
        {
            var a = sel.LastOrDefault(i => i.HasStrength);
            var kind = a?.Kind ?? tool;
            EffectLabel.Text = kind == ToolKind.Spotlight ? Tr.Dim : Tr.Intensity;
            double v = a != null && a.Strength > 0 ? a.Strength : DefaultStrength(kind);
            _syncingSlider = true;
            StrengthSlider.Value = v;
            StrengthText.Text = ((int)v).ToString(CultureInfo.InvariantCulture);
            _syncingSlider = false;
        }
    }

    private bool _syncingSlider;

    private void StrengthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncingSlider || !IsLoaded) return;
        double v = Math.Round(e.NewValue);
        StrengthText.Text = ((int)v).ToString(CultureInfo.InvariantCulture);
        var kind = Surface.Selection.LastOrDefault(i => i.HasStrength) is { } sel ? sel.Kind : Surface.Tool;
        if (kind == ToolKind.Blur) { Surface.BlurStrength = v; _settings.BlurStrength = v; }
        else if (kind == ToolKind.Pixelate) { Surface.PixelateStrength = v; _settings.PixelateStrength = v; }
        else if (kind == ToolKind.Spotlight) { Surface.SpotlightStrength = v; _settings.SpotlightStrength = v; }
        Surface.ApplyStrength(v);
    }

    private double DefaultStrength(ToolKind kind) => kind switch
    {
        ToolKind.Blur => Surface.BlurStrength,
        ToolKind.Pixelate => Surface.PixelateStrength,
        _ => Surface.SpotlightStrength,
    };

    private void StrengthSlider_Wheel(object sender, MouseWheelEventArgs e)
    {
        StrengthSlider.Value = Math.Clamp(StrengthSlider.Value + (e.Delta > 0 ? 1 : -1), StrengthSlider.Minimum, StrengthSlider.Maximum);
        e.Handled = true;
    }

    private void ColorButton_Click(object sender, RoutedEventArgs e)
    {
        if (ColorFloat.Visibility == Visibility.Visible) { HideColorPanel(); return; }
        Picker.SetColor(Surface.CurrentColor, false);
        ShowPanel(ColorFloat, ColorButton);
    }

    private void BuildColorHeader() =>
        ColorHeader.Content = PanelHeader(Tr.Colour, ColorFloat, HideColorPanel);

    /// <summary>Hovering a colour shows it on the selection (or the text being typed) and on the toolbar; null = back to the chosen one.</summary>
    private void PreviewColor(Color? c)
    {
        Surface.PreviewColor(c);
        ColorSwatch.Background = new SolidColorBrush(c ?? Surface.CurrentColor);
        if (_textBox?.Tag is Annotation a) _textBox.Foreground = _textBox.CaretBrush = new SolidColorBrush(c ?? a.Color);
    }

    private void PreviewOutlineColor(Color? c)
    {
        // Choosing a colour while the border is off turns it on, so the preview shows it too.
        Surface.PreviewOutlineColor(c, OutlineShown.Width > 0 ? 0 : _settings.OutlineLastWidth);
        UpdateOutlineButton();
        if (c is { } color) { OutlineRing.Stroke = new SolidColorBrush(color); OutlineRing.StrokeDashArray = null; }
    }

    private void HideColorPanel()
    {
        if (ColorFloat.Visibility != Visibility.Visible) return;
        PreviewColor(null);
        if (ColorFloat.IsKeyboardFocusWithin) _textBox?.Focus();
        FadeOutPanel(ColorFloat);
    }

    // ───────────────────────────── Border (outline) ─────────────────────────────


    /// <summary>The border being edited: the text being typed, else the selected item, else the one for new items.</summary>
    private (double Width, Color Color) OutlineShown => Surface.EditingText is { } t ? (t.OutlineWidth, t.OutlineColor)
        : Surface.Selection.LastOrDefault(i => i.HasOutline) is { } s ? (s.OutlineWidth, s.OutlineColor)
        : (Surface.CurrentOutline, Surface.CurrentOutlineColor);

    /// <summary>Toolbar preview: a square in the shape colour with a ring in the border colour (dashed grey when off).</summary>
    private void UpdateOutlineButton()
    {
        var (w, oc) = OutlineShown;
        OutlineFill.Fill = new SolidColorBrush(Surface.CurrentColor);
        if (w > 0)
        {
            OutlineRing.Stroke = new SolidColorBrush(oc);
            OutlineRing.StrokeDashArray = null;
            OutlineRing.StrokeThickness = Math.Clamp(1.5 + w * 0.35, 2, 4);
            OutlineText.Text = $"{Math.Round(w)} px";
        }
        else
        {
            OutlineRing.Stroke = new SolidColorBrush(Color.FromRgb(0x8A, 0x8A, 0x8A));
            OutlineRing.StrokeDashArray = new DoubleCollection { 2, 1.5 };
            OutlineRing.StrokeThickness = 2;
            OutlineText.Text = Tr.Border;
        }
    }

    private void OutlineButton_Click(object sender, RoutedEventArgs e)
    {
        if (OutlineFloat.Visibility == Visibility.Visible) { HideOutlinePanel(); return; }
        BuildOutlinePanel();
        ShowPanel(OutlineFloat, OutlineButton);
    }

    private void BringPanelForward(Border panel)
    {
        var panels = FloatLayer.Children.OfType<Border>().OrderBy(Panel.GetZIndex);
        int index = 0;
        foreach (var other in panels.Where(other => other != panel))
            Panel.SetZIndex(other, index++);
        Panel.SetZIndex(panel, index);
    }

    private void ShowPanel(Border panel, FrameworkElement anchor)
    {
        if (double.IsNaN(Canvas.GetLeft(panel)))
        {
            var pos = anchor.TranslatePoint(new Point(0, anchor.ActualHeight + 8), FloatLayer);
            Canvas.SetLeft(panel, pos.X);
            Canvas.SetTop(panel, pos.Y);
        }
        panel.Visibility = Visibility.Visible;
        panel.UpdateLayout();
        ClampFloat(panel);
        BringPanelForward(panel);
        panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
    }

    private void HideOutlinePanel()
    {
        if (OutlineFloat.Visibility != Visibility.Visible) return;
        PreviewOutlineColor(null);
        _settings.Save();
        FadeOutPanel(OutlineFloat);
    }

    private static void FadeOutPanel(Border panel)
    {
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(110));
        fade.Completed += (_, _) => { if (panel.Opacity < 0.01) panel.Visibility = Visibility.Collapsed; };
        panel.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>Keeps a floating panel fully inside the window.</summary>
    private void ClampFloat(FrameworkElement panel)
    {
        if (panel.Visibility != Visibility.Visible || FloatLayer.ActualWidth <= 0) return;
        double x = Canvas.GetLeft(panel), y = Canvas.GetTop(panel);
        if (double.IsNaN(x)) x = 0;
        if (double.IsNaN(y)) y = 0;
        x = Math.Clamp(x, 6, Math.Max(6, FloatLayer.ActualWidth - panel.ActualWidth - 6));
        y = Math.Clamp(y, 6, Math.Max(6, FloatLayer.ActualHeight - panel.ActualHeight - 6));
        Canvas.SetLeft(panel, x);
        Canvas.SetTop(panel, y);
    }

    /// <summary>Lets the panel be dragged by <paramref name="handle"/>, inside the window.</summary>
    private void MakeDraggable(FrameworkElement handle, FrameworkElement panel)
    {
        Point start = default, origin = default;
        handle.Cursor = Cursors.SizeAll;
        handle.MouseLeftButtonDown += (_, e) =>
        {
            start = e.GetPosition(FloatLayer);
            origin = new Point(Canvas.GetLeft(panel), Canvas.GetTop(panel));
            handle.CaptureMouse();
            e.Handled = true;
        };
        handle.MouseMove += (_, e) =>
        {
            if (!handle.IsMouseCaptured) return;
            var d = e.GetPosition(FloatLayer) - start;
            Canvas.SetLeft(panel, origin.X + d.X);
            Canvas.SetTop(panel, origin.Y + d.Y);
            ClampFloat(panel);
        };
        handle.MouseLeftButtonUp += (_, _) =>
        {
            if (!handle.IsMouseCaptured) return;
            handle.ReleaseMouseCapture();
        };
    }

    private void SetOutline(double w)
    {
        w = Math.Round(Math.Max(0, w));
        Surface.ApplyOutline(w);
        if (w > 0) _settings.OutlineLastWidth = w;
        UpdateOutlineButton();
    }

    private DockPanel PanelHeader(string title, Border panel, Action closePanel, CheckBox? toggle = null)
    {
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var close = new Button { Style = (Style)FindResource("IconButton"), Height = 26, MinWidth = 26, Padding = new Thickness(0), Margin = new Thickness(6, 0, -6, 0), ToolTip = Tr.CloseEsc,
            Content = new GlyphIcon { Width = 12, Height = 12, Data = Geometry.Parse("M6,6 L18,18 M18,6 L6,18") } };
        close.Click += (_, _) => closePanel();
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        if (toggle != null)
        {
            DockPanel.SetDock(toggle, Dock.Right);
            header.Children.Add(toggle);
        }
        var grab = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, ToolTip = Tr.DragToMove };
        grab.Children.Add(new GlyphIcon { Width = 12, Height = 14, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(-4, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
            FillData = Geometry.Parse("M8,5 A1.6,1.6 0 1 1 7.99,5 M16,5 A1.6,1.6 0 1 1 15.99,5 M8,12 A1.6,1.6 0 1 1 7.99,12 M16,12 A1.6,1.6 0 1 1 15.99,12 M8,19 A1.6,1.6 0 1 1 7.99,19 M16,19 A1.6,1.6 0 1 1 15.99,19") });
        grab.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 14, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
        header.Children.Add(grab);
        MakeDraggable(grab, panel);
        return header;

    }

    private void BuildOutlinePanel()
    {
        var p = OutlineContent;
        p.Children.Clear();
        PreviewOutlineColor(null);
        var muted = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A));
        var shown = OutlineShown;
        bool on = shown.Width > 0;

        var toggle = new CheckBox { Content = on ? Tr.On : Tr.Off, IsChecked = on, Foreground = Brushes.White, MinWidth = 66, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
        p.Children.Add(PanelHeader(Tr.Border, OutlineFloat, HideOutlinePanel, toggle));

        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var name = new TextBlock { Text = Tr.Size, Width = 52, FontSize = 12, Foreground = muted, VerticalAlignment = VerticalAlignment.Center };
        var val = new TextBlock { Text = $"{Math.Round(on ? shown.Width : _settings.OutlineLastWidth)} px", Width = 38, TextAlignment = TextAlignment.Right, FontSize = 12, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(name, Dock.Left);
        DockPanel.SetDock(val, Dock.Right);
        var slider = new Slider { Style = (Style)FindResource("FluentSlider"), Minimum = 1, Maximum = 12, Value = on ? shown.Width : _settings.OutlineLastWidth, Margin = new Thickness(4, 0, 4, 0) };
        bool syncing = false;
        slider.ValueChanged += (_, e) =>
        {
            val.Text = $"{Math.Round(e.NewValue)} px";
            if (syncing) return;
            SetOutline(e.NewValue);
            if (toggle.IsChecked != true) { syncing = true; toggle.IsChecked = true; syncing = false; }
        };
        slider.PreviewMouseWheel += (_, e) => { slider.Value = Math.Clamp(slider.Value + Math.Sign(e.Delta), 1, 12); e.Handled = true; };
        row.Children.Add(name);
        row.Children.Add(val);
        row.Children.Add(slider);
        p.Children.Add(row);

        toggle.Checked += (_, _) => { toggle.Content = Tr.On; if (!syncing) SetOutline(slider.Value); };
        toggle.Unchecked += (_, _) => { toggle.Content = Tr.Off; SetOutline(0); };

        p.Children.Add(new TextBlock { Text = Tr.Colour, FontSize = 12, Foreground = muted, Margin = new Thickness(0, 0, 0, 8) });
        var picker = new ColorPicker();
        picker.SetColor(shown.Color, false);
        picker.ColorPreview += PreviewOutlineColor;
        picker.ColorChanged += c =>
        {
            Surface.ApplyOutlineColor(c);
            _settings.OutlineColor = c.ToString();
            // Picking a colour while it's off means "I want a border".
            if (OutlineShown.Width <= 0) toggle.IsChecked = true;
            UpdateOutlineButton();
        };
        p.Children.Add(picker);
    }

    private void StrokeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncingSlider || !IsLoaded) return;
        double v = Math.Round(e.NewValue);
        StrokeText.Text = $"{v} px";
        StrokePreview.Height = Math.Clamp(v, 1, 10);
        Surface.ApplyStroke(v);
        _settings.StrokeWidth = v;
    }

    private void StrokeSlider_Wheel(object sender, MouseWheelEventArgs e)
    {
        StrokeSlider.Value = Math.Clamp(StrokeSlider.Value + (e.Delta > 0 ? 1 : -1), StrokeSlider.Minimum, StrokeSlider.Maximum);
        e.Handled = true;
    }

    private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncingSlider || !IsLoaded) return;
        double v = Math.Round(e.NewValue);
        FontSizeText.Text = $"{v} px";
        Surface.ApplyFontSize(v);
        if (_textBox != null) { _textBox.FontSize = v; PositionTextBox(); }
        _settings.FontSize = v;
    }

    private void FontSizeSlider_Wheel(object sender, MouseWheelEventArgs e)
    {
        FontSizeSlider.Value = Math.Clamp(FontSizeSlider.Value + (e.Delta > 0 ? 1 : -1), FontSizeSlider.Minimum, FontSizeSlider.Maximum);
        e.Handled = true;
    }

    // ───────────────────────────── Text editing ─────────────────────────────

    private void BeginTextEdit(Annotation a)
    {
        CloseTextBox();
        Surface.CurrentFontSize = a.FontSize;
        Surface.CurrentColor = a.Color;
        Picker.SetColor(a.Color, false);
        UpdateStyleUi();

        var brush = new SolidColorBrush(a.Color);
        _textBox = new TextBox
        {
            Text = a.Text,
            FontFamily = AnnotationSurface.TextFont,
            FontWeight = FontWeights.SemiBold,
            FontSize = a.FontSize,
            Foreground = brush,
            CaretBrush = brush,
            Background = new SolidColorBrush(Color.FromArgb(0x22, 0x3B, 0x82, 0xF6)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(0),
            AcceptsReturn = true,
            AcceptsTab = false,
            MinWidth = Math.Max(20, a.FontSize),
            SelectionBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)),
            Tag = a,
        };
        TextOptions.SetTextFormattingMode(_textBox, TextFormattingMode.Ideal);
        _textBox.PreviewKeyDown += TextBox_PreviewKeyDown;
        _textBox.LostKeyboardFocus += (_, e) =>
        {
            // Keep editing while the user is picking a colour or a size.
            if (e.NewFocus is DependencyObject d && (IsInside(d, ColorFloat) || IsInside(d, OutlineFloat))) return;
            CommitText();
        };
        _textBox.TextChanged += (_, _) => PositionTextBox();
        TextLayer.Children.Add(_textBox);
        PositionTextBox();
        UpdateStyleUi();
        _textBox.Focus();
        _textBox.CaretIndex = _textBox.Text.Length;
    }

    private static bool IsInside(DependencyObject d, DependencyObject? root)
    {
        while (d != null)
        {
            if (root == null) return false;
            if (ReferenceEquals(d, root)) return true;
            d = (d is Visual or System.Windows.Media.Media3D.Visual3D) ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return false;
    }

    /// <summary>A click outside the text being edited only finishes the edit (it must not start a new shape).</summary>
    private void Stage_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_textBox == null || e.OriginalSource is not DependencyObject src || IsInside(src, _textBox)) return;
        CommitText();
        e.Handled = true;
    }

    private void PositionTextBox()
    {
        if (_textBox?.Tag is not Annotation a) return;
        // TextBox content sits ~2px (internal margin) + 1px border from its edge.
        Canvas.SetLeft(_textBox, a.Bounds.X + AnnotationSurface.TextPad - 3);
        Canvas.SetTop(_textBox, a.Bounds.Y + AnnotationSurface.TextPad - 1);
    }

    private void TextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape || (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)))
        {
            CommitText();
            e.Handled = true;
        }
    }

    private void CommitText()
    {
        if (_textBox == null) return;
        var tb = _textBox;
        _textBox = null;
        TextLayer.Children.Remove(tb);
        Surface.EndTextEdit(tb.Text);
        Surface.Focus();
        UpdateStyleUi();
    }

    private void CloseTextBox() => CommitText();

    // ───────────────────────────── Commands ─────────────────────────────

    private void UpdateHistoryButtons()
    {
        UndoButton.IsEnabled = !IsEmpty && Surface.CanUndo;
        RedoButton.IsEnabled = !IsEmpty && Surface.CanRedo;
    }

    private void Undo_Click(object sender, RoutedEventArgs e) { CommitText(); Surface.Undo(); }
    private void Redo_Click(object sender, RoutedEventArgs e) { CommitText(); Surface.Redo(); }
    private void Imgur_Click(object sender, RoutedEventArgs e) => new ImgurWindow(this, FinalImage()).ShowDialog();

    private void Copy_Click(object sender, RoutedEventArgs e) => CopyToClipboard();
    private void Save_Click(object sender, RoutedEventArgs e) => SaveToDisk();
    private void NewCapture_Click(object sender, RoutedEventArgs e) => App.Current.StartCapture(false, IsEmpty ? this : null);
    private void Ocr_Click(object sender, RoutedEventArgs e) => CopyText();
    private void Pin_Click(object sender, RoutedEventArgs e) => PinToScreen();
    private void BeautifyText_Click(object sender, RoutedEventArgs e) => App.Current.ShowTextBeautify();

    private void PinToScreen()
    {
        CommitText();
        new PinWindow(FinalImage(), _screenRect).Show();
    }

    private async void CopyText()
    {
        CommitText();
        OcrButton.IsEnabled = false;
        ShowToast(Tr.ReadingText);
        try
        {
            // OCR the capture without drawings, but with blur/pixelate applied so redacted text stays hidden.
            var text = await Output.RecognizeTextAsync(Surface.ExportForOcr());
            if (text == null) ShowToast(Tr.NoOcrLanguage);
            else if (text.Length == 0) ShowToast(Tr.NoTextFound);
            else if (Output.CopyText(text))
            {
                int lines = text.Split('\n').Length;
                ShowToast(Tr.Spanish ? $"Texto copiado · {lines} {(lines == 1 ? "línea" : "líneas")}" : $"Text copied · {lines} line{(lines == 1 ? "" : "s")}");
            }
            else ShowToast(Tr.ClipboardIsBusyTryAgain);
        }
        catch (Exception ex)
        {
            ShowToast(Tr.OCRFailed + ex.Message);
        }
        finally
        {
            OcrButton.IsEnabled = !IsEmpty;
        }
    }

    private void CopyToClipboard()
    {
        CommitText();
        ShowToast(Output.CopyImage(FinalImage()) ? Tr.CopiedToClipboard : Tr.ClipboardIsBusyTryAgain);
    }

    // Copied shapes, shared by every editor window. The clipboard carries the image plus this mark, so Ctrl+V
    // duplicates the shapes only while that copy is still the latest thing on the clipboard.
    private const string ShapesFormat = "SnapMark.Shapes";
    private static List<Annotation> _copiedShapes = new();
    private static byte[] _copiedMark = Array.Empty<byte>();
    private static int _pasteCount;

    /// <summary>Ctrl+C with shapes selected: the image goes to the clipboard as always and the shapes can be pasted here.</summary>
    private void CopyShapes()
    {
        var shapes = Surface.CopySelection();
        var mark = Guid.NewGuid().ToByteArray();
        if (!Output.CopyImage(FinalImage(), (ShapesFormat, mark))) { ShowToast(Tr.ClipboardIsBusyTryAgain); return; }
        (_copiedShapes, _copiedMark, _pasteCount) = (shapes, mark, 0);
        ShowToast(Tr.ShapesCopied(shapes.Count));
    }

    private bool PasteShapes()
    {
        if (_copiedShapes.Count == 0) return false;
        try
        {
            if (Clipboard.GetData(ShapesFormat) is not MemoryStream ms || !ms.ToArray().AsSpan().StartsWith(_copiedMark)) return false;
        }
        catch (System.Runtime.InteropServices.COMException) { return false; }
        // With these tools a click on the new shape would not move it.
        if (Surface.Tool is ToolKind.Text or ToolKind.Step or ToolKind.Crop) SelectTool(ToolKind.Select);
        double d = ++_pasteCount * 16 / Math.Max(Surface.Zoom, 0.01);
        Surface.Paste(_copiedShapes, new Vector(d, d));
        return true;
    }

    private void SaveToDisk()
    {
        CommitText();
        var file = Output.SaveWithDialog(this, FinalImage());
        if (file != null) ShowToast($"{(Tr.Spanish ? "Guardado" : "Saved")}  {Path.GetFileName(file)}");
    }

    private void ShowToast(string text)
    {
        ToastText.Text = text;
        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new SplineDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(167)), new KeySpline(0, 0, 0, 1)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1700))));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1867))));
        Toast.BeginAnimation(OpacityProperty, anim);
    }

    // ───────────────────────────── Keyboard ─────────────────────────────

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        bool inTextBox = Keyboard.FocusedElement is TextBox;
        bool ctrl = mods.HasFlag(ModifierKeys.Control);

        if (key == Key.Escape && mods == ModifierKeys.None &&
            FloatLayer.Children.OfType<Border>().Where(panel => panel.IsVisible)
                .OrderByDescending(Panel.GetZIndex).FirstOrDefault() is { } front)
        {
            if (front == BgFloat) HideBgPanel();
            else if (front == BeautyFloat) HideBeautyPanel();
            else if (front == ColorFloat) HideColorPanel();
            else HideOutlinePanel();
            e.Handled = true;
            return;
        }

        // No image yet: only the start actions.
        if (IsEmpty)
        {
            if (ctrl && key == Key.N) { App.Current.StartCapture(false, this); e.Handled = true; }
            else if (ctrl && key == Key.O) { App.Current.OpenImageDialog(this); e.Handled = true; }
            else if (ctrl && key == Key.V) { App.Current.OpenFromClipboard(); e.Handled = true; }
            else if (ctrl && key == Key.T) { App.Current.ShowTextBeautify(); e.Handled = true; }
            else if (key == Key.Escape && mods == ModifierKeys.None) { Close(); e.Handled = true; }
            else if (!inTextBox) e.Handled = true;
            base.OnPreviewKeyDown(e);
            return;
        }

        if (_refining && !ctrl)
        {
            switch (key)
            {
                case Key.Escape: if (_selection != null) ClearSelection(); else EndRefine(); break;
                case Key.Enter: if (_selection != null) ApplySelection(); else EndRefine(); break;
                case Key.X: SetRefineMode(!BrushLayer.ToBackground); break;
                case Key.OemOpenBrackets: RefineSizeSlider.Value = Math.Max(RefineSizeSlider.Minimum, RefineSizeSlider.Value * 0.8); break;
                case Key.OemCloseBrackets: RefineSizeSlider.Value = Math.Min(RefineSizeSlider.Maximum, RefineSizeSlider.Value * 1.25); break;
            }
            e.Handled = true; // tool shortcuts are off while refining
            return;
        }

        if (ctrl && key == Key.S) { SaveToDisk(); e.Handled = true; return; }
        if (ctrl && key == Key.N) { App.Current.StartCapture(false); e.Handled = true; return; }
        if (ctrl && key == Key.P) { PinToScreen(); e.Handled = true; return; }
        if (ctrl && key == Key.T) { App.Current.ShowTextBeautify(); e.Handled = true; return; }
        if (ctrl && key == Key.O) { App.Current.OpenImageDialog(this); e.Handled = true; return; }
        if (ctrl && mods.HasFlag(ModifierKeys.Shift) && key == Key.C) { CopyText(); e.Handled = true; return; }
        if (inTextBox) { base.OnPreviewKeyDown(e); return; }

        if (Surface.Tool == ToolKind.Crop && mods == ModifierKeys.None)
        {
            if (key == Key.Enter) { ApplyCrop(); e.Handled = true; return; }
            if (key == Key.Escape) { SelectTool(ToolKind.Select); e.Handled = true; return; }
        }

        if (ctrl)
        {
            switch (key)
            {
                case Key.C when Surface.Selected != null: CopyShapes(); e.Handled = true; return;
                case Key.C: CopyToClipboard(); e.Handled = true; return;
                case Key.V when !_refining && PasteShapes(): e.Handled = true; return;
                case Key.V when ImageTools.ClipboardHasImage(): App.Current.OpenFromClipboard(); e.Handled = true; return;
                case Key.Z when mods.HasFlag(ModifierKeys.Shift): Surface.Redo(); e.Handled = true; return;
                case Key.Z: Surface.Undo(); e.Handled = true; return;
                case Key.Y: Surface.Redo(); e.Handled = true; return;
                case Key.D0: case Key.NumPad0: FitZoom(); e.Handled = true; return;
                case Key.D1: case Key.NumPad1: _autoFit = false; SetZoom(NaturalZoom); e.Handled = true; return;
                case Key.OemPlus: case Key.Add: _autoFit = false; SetZoom(ZoomTransform.ScaleX * 1.15); e.Handled = true; return;
                case Key.OemMinus: case Key.Subtract: _autoFit = false; SetZoom(ZoomTransform.ScaleX / 1.15); e.Handled = true; return;
            }
            base.OnPreviewKeyDown(e);
            return;
        }

        if (mods == ModifierKeys.None || mods == ModifierKeys.Shift)
        {
            double step = mods.HasFlag(ModifierKeys.Shift) ? 10 : 1;
            switch (key)
            {
                case Key.Delete: case Key.Back: Surface.DeleteSelected(); e.Handled = true; return;
                case Key.Escape: Surface.Select(null); e.Handled = true; return;
                case Key.Left when Surface.Selected != null: Surface.Nudge(-step, 0); e.Handled = true; return;
                case Key.Right when Surface.Selected != null: Surface.Nudge(step, 0); e.Handled = true; return;
                case Key.Up when Surface.Selected != null: Surface.Nudge(0, -step); e.Handled = true; return;
                case Key.Down when Surface.Selected != null: Surface.Nudge(0, step); e.Handled = true; return;
                case Key.Enter when Surface.Selected is { Kind: ToolKind.Text } t:
                    Surface.EditText(t);
                    e.Handled = true; return;
            }

            if (mods == ModifierKeys.None)
            {
                ToolKind? tool = key switch
                {
                    Key.V => ToolKind.Select, Key.A => ToolKind.Arrow, Key.C => ToolKind.CurvedArrow, Key.L => ToolKind.Line,
                    Key.R => ToolKind.Rectangle, Key.E => ToolKind.Ellipse, Key.P => ToolKind.Pen, Key.T => ToolKind.Text, Key.N => ToolKind.Step,
                    Key.B => ToolKind.Blur, Key.X => ToolKind.Pixelate, Key.H => ToolKind.Highlighter,
                    Key.F => ToolKind.Spotlight, Key.K => ToolKind.Crop, _ => null,
                };
                if (tool is { } t2) { SelectTool(t2); e.Handled = true; return; }
            }
        }
        base.OnPreviewKeyDown(e);
    }

    // ───────────────────────────── Image changes / crop ─────────────────────────────

    private void UpdateImageInfo()
    {
        if (Surface.Image is not { } img) return;
        Shadow.Width = img.PixelWidth;
        Shadow.Height = img.PixelHeight;
        Title = $"{App.AppTitle}  —  {img.PixelWidth} × {img.PixelHeight}";
        string size = $"{img.PixelWidth} × {img.PixelHeight} px";
        if (_settings.Beautify)
        {
            int pad = (int)Math.Round(_settings.BeautyPadding) * 2;
            size += $"   ·   {(Tr.Spanish ? "con marco" : "framed")} {img.PixelWidth + pad} × {img.PixelHeight + pad}";
        }
        SizeText.Text = size;
    }

    private void OnImageChanged()
    {
        _imageChanged = true;
        if (!ReferenceEquals(Surface.Image, _bgResult))
        {
            if (_refining) ClearSelection();
            SyncBackgroundState();
            if (!ReferenceEquals(Surface.Image, _bgResult))
            {
                _bgMode = "Original";
                if (_refining) EndRefine();
            }
            if (BgFloat.IsVisible && !_bgBusy) BuildBgPanel(null);
        }
        UpdateImageInfo();
        ApplyBeautyPreview();
        FitZoom();
    }

    /// <summary>Beautify's rounded corners; off while cropping, where they would cut the corner grips.</summary>
    private void UpdateSurfaceClip()
    {
        double r = _settings.Beautify && Surface.CropRect == null ? _settings.BeautyRadius : 0;
        Surface.Clip = r > 0 && Surface.Image is { } img ? new RectangleGeometry(new Rect(0, 0, img.PixelWidth, img.PixelHeight), r, r) : null;
    }

    private void OnCropChanged()
    {
        UpdateSurfaceClip();
        if (Surface.CropRect is Rect r) CropSizeText.Text = $"{Math.Round(r.Width)} × {Math.Round(r.Height)}";
    }

    private void ApplyCrop()
    {
        Surface.ApplyCrop();
        SelectTool(ToolKind.Select);
    }

    private void CropApply_Click(object sender, RoutedEventArgs e) => ApplyCrop();
    private void CropCancel_Click(object sender, RoutedEventArgs e) => SelectTool(ToolKind.Select);

    // ───────────────────────────── Beautify ─────────────────────────────

    /// <summary>What is copied / saved / pinned: the flattened capture, framed when Beautify is on.</summary>
    private BitmapSource FinalImage()
    {
        CommitText();
        var flat = Surface.Export();
        return _settings.Beautify ? Beautify.Compose(flat, _settings) : flat;
    }

    private void BeautyButton_Click(object sender, RoutedEventArgs e)
    {
        if (BeautyFloat.IsVisible) { HideBeautyPanel(); return; }
        // Off → opening it means "beautify this": switch on with the gradient that stands out best against this image.
        if (!_settings.Beautify && Surface.Image != null)
        {
            _settings.Beautify = true;
            _settings.BeautyBackground = Beautify.BestFor(Surface.Image);
            ApplyBeautyPreview();
        }
        BuildBeautyPanel();
        ShowPanel(BeautyFloat, BeautyButton);
    }

    private void HideBeautyPanel()
    {
        BeautyFloat.Visibility = Visibility.Collapsed;
        _settings.Save();
        if (_settings.Beautify) SetFrameGradient(_settings.BeautyBackground, true);
    }

    private void HideBgPanel()
    {
        BgFloat.Visibility = Visibility.Collapsed;
        EndReplacePreview();
    }

    private LinearGradientBrush? _frameBrush;

    /// <summary>Shows a preset behind the image, cross-fading the gradient colours smoothly from the current ones.</summary>
    private void SetFrameGradient(int preset, bool animate)
    {
        var (_, from, to) = Beautify.Presets[Math.Clamp(preset, 0, Beautify.Presets.Length - 1)];
        bool fresh = _frameBrush == null || !ReferenceEquals(BeautyFrame.Background, _frameBrush);
        _frameBrush ??= new LinearGradientBrush(from, to, new Point(0, 0), new Point(1, 1));
        if (!ReferenceEquals(BeautyFrame.Background, _frameBrush)) BeautyFrame.Background = _frameBrush;
        var d = TimeSpan.FromMilliseconds(animate && !fresh ? 220 : 0);
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        _frameBrush.GradientStops[0].BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(from, d) { EasingFunction = ease });
        _frameBrush.GradientStops[1].BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(to, d) { EasingFunction = ease });
    }

    private void ApplyBeautyPreview()
    {
        var img = Surface.Image;
        if (img == null) return;
        bool on = _settings.Beautify;
        double r = on ? _settings.BeautyRadius : 0;
        BeautyFrame.Padding = on ? new Thickness(Math.Round(_settings.BeautyPadding)) : new Thickness(0);
        if (on) SetFrameGradient(_settings.BeautyBackground, true); else BeautyFrame.Background = Brushes.Transparent;
        Shadow.CornerRadius = new CornerRadius(r);
        Shadow.Effect = !on ? _defaultShadow : _settings.BeautyShadow ? Beautify.MakeShadow() : null;
        // Cut-out subjects: no rectangular shadow box; with Beautify the shadow follows the subject instead.
        bool cutout = Surface.HasTransparency;
        Shadow.Visibility = cutout ? Visibility.Collapsed : Visibility.Visible;
        ImageHost.Effect = cutout && on && _settings.BeautyShadow ? Beautify.MakeShadow() : null;
        UpdateSurfaceClip();
        BusyShade.RadiusX = BusyShade.RadiusY = r;
        BeautyButton.Foreground = on ? (Brush)FindResource("Accent") : new SolidColorBrush(Color.FromRgb(0xCF, 0xCF, 0xCF));
        UpdateImageInfo();
        if (_autoFit) Dispatcher.BeginInvoke(FitZoom, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static readonly Geometry Sparkle = Geometry.Parse("M11,3 L12.9,9.1 L19,11 L12.9,12.9 L11,19 L9.1,12.9 L3,11 L9.1,9.1 Z");

    private void BuildBeautyPanel()
    {
        var p = BeautyContent;
        p.Children.Clear();
        var muted = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A));

        var toggle = new CheckBox { Content = _settings.Beautify ? Tr.On : Tr.Off, Foreground = Brushes.White, IsChecked = _settings.Beautify, VerticalAlignment = VerticalAlignment.Center, MinWidth = 72 };
        toggle.Checked += (_, _) => { toggle.Content = Tr.On; _settings.Beautify = true; ApplyBeautyPreview(); };
        toggle.Unchecked += (_, _) => { toggle.Content = Tr.Off; _settings.Beautify = false; ApplyBeautyPreview(); };
        p.Children.Add(PanelHeader(Tr.Beautify, BeautyFloat, HideBeautyPanel, toggle));

        // The three backgrounds that stand out best against this image, best first.
        int[] top = Surface.Image != null ? Beautify.Ranked(Surface.Image).Take(3).ToArray() : Array.Empty<int>();
        int current = Array.IndexOf(top, _settings.BeautyBackground);

        var bgRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var matchContent = new StackPanel { Orientation = Orientation.Horizontal };
        matchContent.Children.Add(new GlyphIcon { Width = 13, Height = 13, Margin = new Thickness(0, 0, 6, 0), Foreground = new SolidColorBrush(Color.FromRgb(0xFA, 0xCC, 0x15)), FillData = Sparkle });
        matchContent.Children.Add(new TextBlock { Text = Tr.BestMatch, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });
        var rank = new TextBlock
        {
            FontSize = 11, Opacity = 0.65, Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        string RankLabel() => current >= 0 ? $"{current + 1}/{top.Length}" : $"·{top.Length}";
        if (top.Length > 0)
        {
            rank.Text = RankLabel();
            matchContent.Children.Add(rank);
        }
        var borders = new Border[Beautify.Presets.Length];
        var idleBorder = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255));

        void SelectBackground(int index)
        {
            _settings.BeautyBackground = index;
            current = Array.IndexOf(top, index);
            rank.Text = RankLabel();
            for (int i = 0; i < borders.Length; i++)
            {
                borders[i].BorderThickness = new Thickness(i == index ? 2 : 1);
                borders[i].BorderBrush = i == index ? Brushes.White : idleBorder;
            }
            if (toggle.IsChecked == true) ApplyBeautyPreview();
            else toggle.IsChecked = true;
        }

        var match = new Button
        {
            Style = (Style)FindResource("GhostButton"), Content = matchContent, Padding = new Thickness(9, 4, 9, 4), FontSize = 11.5,
            BorderThickness = new Thickness(1), Focusable = false,
            ToolTip = Tr.BestMatchTooltip,
        };
        match.Click += (_, _) =>
        {
            if (top.Length == 0) return;
            SelectBackground(top[(current + 1) % top.Length]);
        };
        DockPanel.SetDock(match, Dock.Right);
        bgRow.Children.Add(match);
        bgRow.Children.Add(new TextBlock { Text = Tr.Background, Foreground = muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        p.Children.Add(bgRow);

        var swatches = new WrapPanel { Margin = new Thickness(-3, 0, -3, 10) };
        for (int i = 0; i < Beautify.Presets.Length; i++)
        {
            int idx = i;
            bool selected = i == _settings.BeautyBackground;
            var sw = borders[i] = new Border
            {
                Width = 36, Height = 26, CornerRadius = new CornerRadius(6),
                Background = Beautify.MakeBrush(i),
                BorderBrush = selected ? Brushes.White : idleBorder,
                BorderThickness = new Thickness(selected ? 2 : 1),
            };
            var cell = new Grid { Margin = new Thickness(3), Cursor = Cursors.Hand, ToolTip = Tr.Preset(Beautify.Presets[i].Name) + (Array.IndexOf(top, i) is var r and >= 0 ? $" · {Tr.BestMatch} {r + 1}" : "") };
            cell.Children.Add(sw);
            if (Array.IndexOf(top, i) >= 0)
            {
                // Small ✦ badge on the suggested backgrounds.
                cell.Children.Add(new Border
                {
                    Width = 14, Height = 14, CornerRadius = new CornerRadius(7), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, -5, -5, 0), Background = new SolidColorBrush(Color.FromRgb(0x1F, 0x1F, 0x1F)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 255, 255, 255)), BorderThickness = new Thickness(1), IsHitTestVisible = false,
                    Child = new GlyphIcon { Width = 9, Height = 9, Foreground = new SolidColorBrush(Color.FromRgb(0xFA, 0xCC, 0x15)), FillData = Sparkle },
                });
            }
            // Hover previews the gradient on the image straight away; leaving goes back to the chosen one.
            cell.MouseEnter += (_, _) => { if (_settings.Beautify) SetFrameGradient(idx, true); sw.BorderBrush = Brushes.White; };
            cell.MouseLeave += (_, _) =>
            {
                if (_settings.Beautify) SetFrameGradient(_settings.BeautyBackground, true);
                if (idx != _settings.BeautyBackground) sw.BorderBrush = idleBorder;
            };
            cell.MouseLeftButtonUp += (_, _) => SelectBackground(idx);
            swatches.Children.Add(cell);
        }
        p.Children.Add(swatches);

        p.Children.Add(BeautySlider(Tr.Padding, 0, 200, _settings.BeautyPadding, v => _settings.BeautyPadding = v));
        p.Children.Add(BeautySlider(Tr.Corners, 0, 40, _settings.BeautyRadius, v => _settings.BeautyRadius = v));

        var shadow = new CheckBox { Content = Tr.Shadow, Foreground = Brushes.White, IsChecked = _settings.BeautyShadow, Margin = new Thickness(0, 6, 0, 0) };
        shadow.Checked += (_, _) => { _settings.BeautyShadow = true; ApplyBeautyPreview(); };
        shadow.Unchecked += (_, _) => { _settings.BeautyShadow = false; ApplyBeautyPreview(); };
        p.Children.Add(shadow);
    }

    private FrameworkElement BeautySlider(string label, double min, double max, double value, Action<double> set)
    {
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        var name = new TextBlock { Text = label, Width = 62, FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A)), VerticalAlignment = VerticalAlignment.Center };
        var val = new TextBlock { Text = $"{value:0}", Width = 30, TextAlignment = TextAlignment.Right, FontSize = 12, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(name, Dock.Left);
        DockPanel.SetDock(val, Dock.Right);
        var slider = new Slider { Style = (Style)FindResource("FluentSlider"), Minimum = min, Maximum = max, Value = value, Margin = new Thickness(4, 0, 4, 0) };
        slider.ValueChanged += (_, e) =>
        {
            set(Math.Round(e.NewValue));
            val.Text = $"{Math.Round(e.NewValue):0}";
            if (!_settings.Beautify) { _settings.Beautify = true; BuildBeautyPanelDeferred(); }
            ApplyBeautyPreview();
        };
        row.Children.Add(name);
        row.Children.Add(val);
        row.Children.Add(slider);
        return row;
    }

    /// <summary>Rebuilds the panel (to tick "On") without destroying the slider being dragged.</summary>
    private void BuildBeautyPanelDeferred()
    {
        if (BeautyContent.Children.Count > 0 && BeautyContent.Children[0] is DockPanel header && header.Children[0] is CheckBox cb)
            cb.IsChecked = true;
    }

    // ───────────────────────────── Open / drop ─────────────────────────────

    private void Open_Click(object sender, RoutedEventArgs e) => App.Current.OpenImageDialog(this);

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent("PNG") || e.Data.GetDataPresent(DataFormats.Bitmap)
            ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        // Dropped images open in their own editor window so the current work is never replaced.
        App.Current.OpenDropped(e.Data);
        e.Handled = true;
    }

    // ───────────────────────────── Background (AI) ─────────────────────────────

    private BitmapSource? _bgOriginal;     // image before any background operation
    private BitmapSource? _bgResult;       // last image we produced (to know if the user changed it since)
    private byte[]? _bgMask;
    private object _bgSession = new();
    private string _bgMode = "Original";
    private int _bgBlur = 12;
    private int _bgReplace = 5;            // gradient preset (5 = Snow, the soft white one)
    private bool _bgBusy;
    private System.Threading.CancellationTokenSource? _bgDownload;
    /// <summary>Each image we produced → the original and mask behind it, so undo / redo keep the right mask for refining.</summary>
    private sealed record BackgroundState(BitmapSource Original, byte[] Mask, byte[]? Protect, string Mode,
        int Blur, int Replace, int Feather, int Shift, bool Smart, int Amount, int? Focus);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource, BackgroundState> _bgStates = new();
    private byte[]? _protect;
    private int _feather, _shift, _amount = 100;
    private int? _focus;
    private bool _preferSmartDepth = true;
    private bool UseSmartDepth => _preferSmartDepth && BackgroundRemover.CanFocus;
    private bool _pickFocus;
    private bool _refining;


    private void BgButton_Click(object sender, RoutedEventArgs e)
    {
        if (BgFloat.IsVisible) { HideBgPanel(); return; }
        SyncBackgroundState();
        BuildBgPanel(null);
        ShowPanel(BgFloat, BgButton);
    }

    private void BuildBgPanel(string? status)
    {
        BgScroll.MaxHeight = Math.Max(160, Math.Min(460, FloatLayer.ActualHeight - 46));
        var p = BgContent;
        p.Children.Clear();
        var muted = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A));
        p.Children.Add(PanelHeader(Tr.Background, BgFloat, HideBgPanel));
        p.Children.Add(new TextBlock { Text = Tr.LocalSubjectDetection, FontSize = 12, Foreground = muted, Margin = new Thickness(0, 2, 0, 12) });

        var missing = BackgroundRemover.Missing();
        bool upgrade = BackgroundRemover.IsReady();
        int mb = (int)Math.Round(missing.Sum(m => m.Size) / 1e6);
        if (missing.Length > 0 && (!upgrade || !_skipSetup || _bgDownload != null))
        {
            // First use: ask before downloading anything.
            p.Children.Add(new TextBlock
            {
                Text = upgrade ? Tr.NewImprovementsForYourPhotos : Tr.RemoveBlurOrReplaceBackgrounds,
                TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 10),
            });
            foreach (var line in missing.Select(BackgroundRemover.Feature).Distinct()
                .Append(Tr.Spanish ? $"Descarga única · {mb} MB" : $"One-time download · {mb} MB")
                .Append(Tr.OfflinePrivacy))
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
                row.Children.Add(new GlyphIcon { Width = 14, Height = 14, Foreground = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E)), Data = Geometry.Parse("M5,12.5 L10,17.5 L19,7"), Margin = new Thickness(0, 0, 8, 0) });
                row.Children.Add(new TextBlock { Text = line, FontSize = 12, Foreground = muted, VerticalAlignment = VerticalAlignment.Center });
                p.Children.Add(row);
            }
            if (_bgDownload != null)
            {
                p.Children.Add(new TextBlock { Text = Tr.SetupHint, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = muted, Margin = new Thickness(0, 10, 0, 8) });
                var cancel = new Button { Style = (Style)FindResource("GhostButton"), Content = Tr.Cancel, HorizontalAlignment = HorizontalAlignment.Left };
                cancel.Click += (_, _) => _bgDownload?.Cancel();
                p.Children.Add(cancel);
            }
            else
            {
                if (status != null) p.Children.Add(new TextBlock { Text = status, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71)), Margin = new Thickness(0, 8, 0, 0) });
                var buttons = new UniformGrid { Columns = 2, Margin = new Thickness(-3, 12, -3, 0) };
                var later = new Button { Style = (Style)FindResource("GhostButton"), Content = upgrade ? Tr.UseCurrentTools : Tr.NotNow, Padding = new Thickness(4,6,4,6), Margin = new Thickness(3) };
                later.Click += (_, _) => { if (!upgrade) HideBgPanel(); else { _skipSetup = true; BuildBgPanel(null); } };
                var dl = new Button { Style = (Style)FindResource("PrimaryButton"), Content = status != null ? Tr.Retry : upgrade ? Tr.GetImprovements : Tr.EnableTools, Padding = new Thickness(4,6,4,6), Margin = new Thickness(3) };
                dl.Click += (_, _) => DownloadModel();
                buttons.Children.Add(later);
                buttons.Children.Add(dl);
                p.Children.Add(buttons);
            }
            return;
        }

        if (missing.Length > 0)
        {
            var get = new Button { Style = (Style)FindResource("GhostButton"), Content = $"{Tr.GetImprovements} · {mb} MB", IsEnabled = !_bgBusy };
            get.Click += (_, _) => DownloadModel();
            p.Children.Add(get);
        }

        // Mode buttons
        var modes = new UniformGrid { Columns = 4, Margin = new Thickness(-2, 0, -2, 10) };
        foreach (var (mode, label) in new[] { ("Original", "Original"), ("Remove", Tr.Remove), ("Blur", Tr.Blur), ("Replace", Tr.Replace) })
        {
            var b = new Button
            {
                Style = (Style)FindResource(_bgMode == mode ? "PrimaryButton" : "GhostButton"),
                Content = label, Margin = new Thickness(2), Padding = new Thickness(4, 6, 4, 6), FontSize = 12, IsEnabled = !_bgBusy,
            };
            b.Click += (_, _) =>
            {
                if (_bgMode != mode) _bgSession = new object(); // each mode change = its own undo step
                _bgMode = mode;
                ApplyBackground();
            };
            modes.Children.Add(b);
        }
        p.Children.Add(modes);

        void SliderRow(string title, int value, int min, int max, string unit, Action<int> set)
        {
            var row = new DockPanel { Margin = new Thickness(0,4,0,4) };
            row.Children.Add(new TextBlock { Text = title, Width = 98, Foreground = muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            var val = new TextBlock { Text = value + unit, Width = 48, TextAlignment = TextAlignment.Right, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(val, Dock.Right);
            row.Children.Add(val);
            var slider = new Slider { Style = (Style)FindResource("FluentSlider"), Minimum = min, Maximum = max, Value = value, IsSnapToTickEnabled = true, TickFrequency = 1 };
            slider.PreviewMouseLeftButtonDown += (_, _) => _bgSession = new object();
            slider.ValueChanged += (_, e) =>
            {
                int next = (int)Math.Round(e.NewValue);
                set(next);
                val.Text = next + unit;
                _replacePreviews.Clear();
                ++_previewToken;
                ApplyBackground(false);
            };
            row.Children.Add(slider);
            p.Children.Add(row);
        }
        if (_bgMode == "Blur")
        {
            if (BackgroundRemover.CanFocus)
            {
                var options = new UniformGrid { Columns = 2 };
                foreach (bool smart in new[] { false, true })
                {
                    var toggle = new Button { Style = (Style)FindResource(smart == UseSmartDepth ? "PrimaryButton" : "GhostButton"),
                        Content = smart ? Tr.SmartDepth : Tr.Uniform, Margin = new Thickness(2) };
                    toggle.Click += (_, _) => { _preferSmartDepth = smart; _bgSession = new object(); ApplyBackground(); };
                    options.Children.Add(toggle);
                }
                p.Children.Add(options);
            }
            SliderRow(Tr.Blur, _bgBlur, 1, 40, "", v => _bgBlur = v);
            if (UseSmartDepth)
            {
                SliderRow(Tr.DepthEffect, _amount, 0, 100, "%", v => _amount = v);
                var focus = new Button { Style = (Style)FindResource("GhostButton"), IsEnabled = !_bgBusy,
                    Content = _focus == null ? Tr.PickAFocusPoint : Tr.ResetFocusToSubject,
                    ToolTip = Tr.FocusTooltip };
                focus.Click += (_, _) =>
                {
                    if (_focus == null) StartRefine(true);
                    else { _focus = null; _bgSession = new object(); ApplyBackground(); }
                };
                p.Children.Add(focus);
            }
        }
        else if (_bgMode == "Replace")
        {
            var wrap = new WrapPanel { Margin = new Thickness(-3, 0, -3, 0) };
            for (int i = 0; i < Beautify.Presets.Length; i++)
                wrap.Children.Add(BgSwatch(Beautify.MakeBrush(i), i));
            p.Children.Add(wrap);
        }
        else if (_bgMode == "Remove")
        {
            p.Children.Add(new TextBlock
            {
                Text = Tr.TransparentBackgroundSaveAsPNG,
                TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = muted,
            });
        }

        if (_bgMode != "Original" && _bgMask != null && !_bgBusy)
        {
            SliderRow(Tr.EdgeSoftness, _feather, 0, 40, " px", v => _feather = v);
            SliderRow(Tr.EdgeOffset, _shift, -12, 12, " px", v => _shift = v);
            var refineRow = new StackPanel { Orientation = Orientation.Horizontal };
            refineRow.Children.Add(new GlyphIcon { Width = 16, Height = 16, Data = Geometry.Parse("M4,20 L5,15.5 L16,4.5 L19.5,8 L8.5,19 Z M13.5,7 L17,10.5"), Margin = new Thickness(0, 0, 8, 0) });
            refineRow.Children.Add(new TextBlock { Text = BackgroundRemover.CanSelect ? Tr.RefineBrushOrSelectObject : Tr.RefineWithABrush, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
            var refine = new Button { Style = (Style)FindResource("GhostButton"), Content = refineRow, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 12, 0, 0) };
            refine.Click += (_, _) => StartRefine();
            p.Children.Add(refine);
            p.Children.Add(new TextBlock
            {
                Text = Tr.EdgeHint, TextWrapping = TextWrapping.Wrap,
                FontSize = 11.5, Foreground = muted, Margin = new Thickness(0, 6, 0, 0),
            });
        }

        if (status != null)
            p.Children.Add(new TextBlock { Text = status, FontSize = 12, Foreground = muted, Margin = new Thickness(0, 8, 0, 0) });
    }

    /// <summary>After undo / redo the current image may be one of our earlier results: pick up its mask.</summary>
    private void SyncBackgroundState()
    {
        if (Surface.Image is { } img && !ReferenceEquals(img, _bgResult) && _bgStates.TryGetValue(img, out var st))
        {
            _bgResult = img;
            _bgOriginal = st.Original;
            _bgMask = st.Mask;
            _protect = st.Protect;
            _bgMode = st.Mode;
            _bgBlur = st.Blur;
            _bgReplace = st.Replace;
            _feather = st.Feather;
            _shift = st.Shift;
            _preferSmartDepth = st.Smart;
            _amount = st.Amount;
            _focus = st.Focus;
            _bgSession = new object();
        }
    }

    // ───────────────────────────── Refine brush ─────────────────────────────

    private void StartRefine(bool focus = false)
    {
        SyncBackgroundState();
        if (_bgMask == null || !ReferenceEquals(Surface.Image, _bgResult))
        {
            ShowToast(Tr.ApplyRemoveBlurOrReplace);
            return;
        }
        CommitText();
        Surface.Select(null);
        HideBgPanel();
        _refining = true;
        BrushLayer.Visibility = Visibility.Visible;
        _pickFocus = focus;
        ProtectButton.Visibility = _bgMode == "Blur" && !focus ? Visibility.Visible : Visibility.Collapsed;
        ObjectButton.Visibility = BackgroundRemover.CanSelect && !focus ? Visibility.Visible : Visibility.Collapsed;
        RefineBgButton.Visibility = RefineFgButton.Visibility = focus ? Visibility.Collapsed : Visibility.Visible;
        SetRefineMode(!focus);
        PickMode(focus);
        UpdateBrushSize();
        UpdateStyleUi();
        ShowToast(focus ? Tr.FocusPrompt : BackgroundRemover.CanSelect ? Tr.RefinePrompt : Tr.PaintToRefineXSwitches);
    }

    private void EndRefine()
    {
        if (!_refining) return;
        _refining = _pickFocus = false;
        PickMode(false);
        BrushLayer.ClearStroke();
        BrushLayer.Visibility = Visibility.Collapsed;
        UpdateStyleUi();
        Surface.Focus();
    }

    private void SetRefineMode(bool toBackground, bool protect = false)
    {
        ClearSelection();
        BrushLayer.Protect = protect;
        ProtectButton.Style = (Style)FindResource(protect ? "PrimaryButton" : "GhostButton");
        BrushLayer.ToBackground = toBackground;
        RefineBgButton.Style = (Style)FindResource(toBackground ? "PrimaryButton" : "GhostButton");
        RefineFgButton.Style = (Style)FindResource(toBackground || protect ? "GhostButton" : "PrimaryButton");
        BrushLayer.InvalidateVisual();
    }

    private byte[]? _selection;
    private BitmapSource? _selectedImage;
    private Point _picked;
    private int _choice, _pickGeneration;

    private void ClearSelection()
    {
        ++_pickGeneration;
        _selection = null;
        _selectedImage = null;
        ObjectPreview.Source = null;
        NextMask.Visibility = ApplyMask.Visibility = Visibility.Collapsed;
    }

    private void PickMode(bool pick)
    {
        ClearSelection();
        BrushLayer.Pick = pick;
        HintText.Text = pick ? (_pickFocus ? Tr.ClickToSetFocusEsc : Tr.ObjectPreviewHint) : RefineHint;
        BrushLayer.Cursor = pick ? Cursors.Cross : Cursors.None;
        ObjectButton.Content = pick ? Tr.UseBrush : Tr.SelectObject;
        RefineSizeSlider.Visibility = RefineSizeText.Visibility = pick ? Visibility.Collapsed : Visibility.Visible;
        BrushLayer.InvalidateVisual();
    }

    private void Protect_Click(object sender, RoutedEventArgs e) => SetRefineMode(false, true);
    private void Object_Click(object sender, RoutedEventArgs e)
    {
        PickMode(!BrushLayer.Pick);
        if (BrushLayer.Pick) ShowToast(Tr.SelectObjectHint);
    }
    private void NextMask_Click(object sender, RoutedEventArgs e) => PreviewObject(_picked, (_choice+1)%3);
    private void ApplyMask_Click(object sender, RoutedEventArgs e) => ApplySelection();
    private void ApplySelection()
    {
        var selection = _selection;
        bool valid = ReferenceEquals(Surface.Image, _selectedImage);
        ClearSelection();
        if (valid && selection != null) OnRefineStroke(selection, 0);
    }

    private void PickObject(Point point) => PreviewObject(point, 0);
    private async void PreviewObject(Point point, int choice)
    {
        SyncBackgroundState();
        if (_bgBusy || _bgOriginal is not { } original || !ReferenceEquals(Surface.Image, _bgResult)) return;
        ClearSelection();
        int generation = _pickGeneration;
        var start = Surface.Image;
        int w = original.PixelWidth, h = original.PixelHeight;
        if (_pickFocus)
        {
            if (!UseSmartDepth) { EndRefine(); return; }
            var depth = BackgroundRemover.DepthMap(original);
            _focus = depth[Math.Clamp((int)point.Y,0,h-1)*w + Math.Clamp((int)point.X,0,w-1)];
            EndRefine();
            _bgSession = new object();
            await ApplyBackgroundAsync(true);
            if (IsVisible) ShowPanel(BgFloat, BgButton);
            return;
        }
        BrushLayer.Busy = _bgBusy = true;
        ShowBusy("Object", 200);
        try
        {
            var mask = await Task.Run(() => BackgroundRemover.SelectObject(original, point.X, point.Y, choice));
            if (generation != _pickGeneration || !ReferenceEquals(start, Surface.Image)) return;
            _selection = mask;
            _selectedImage = start;
            _picked = point;
            _choice = choice;
            var pixels = new byte[mask.Length * 4];
            var color = BrushLayer.Protect ? Colors.DeepSkyBlue : BrushLayer.ToBackground ? Colors.Tomato : Colors.SpringGreen;
            for (int i = 0; i < mask.Length; i++)
            {
                pixels[4*i] = color.B; pixels[4*i+1] = color.G; pixels[4*i+2] = color.R;
                pixels[4*i+3] = (byte)(mask[i]/2);
            }
            ObjectPreview.Source = BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);
            NextMask.Visibility = ApplyMask.Visibility = Visibility.Visible;
            NextMask.Content = $"{Tr.Next} · {choice+1}/3";
        }
        catch { ShowToast(Tr.SelectionError); }
        finally { BrushLayer.Busy = _bgBusy = false; HideBusy(); }
    }

    private void RefineBg_Click(object sender, RoutedEventArgs e) => SetRefineMode(true);
    private void RefineFg_Click(object sender, RoutedEventArgs e) => SetRefineMode(false);
    private void RefineDone_Click(object sender, RoutedEventArgs e) => EndRefine();

    private void RefineSize_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (RefineSizeText == null) return;
        RefineSizeText.Text = $"{Math.Round(e.NewValue)}";
        UpdateBrushSize();
    }

    /// <summary>The slider is the brush diameter on screen; the layer works in image pixels.</summary>
    private void UpdateBrushSize()
    {
        if (BrushLayer == null || RefineSizeSlider == null) return;
        double z = Math.Max(0.01, ZoomTransform.ScaleX);
        BrushLayer.Zoom = z;
        BrushLayer.Radius = RefineSizeSlider.Value / 2 / z;
        BrushLayer.InvalidateVisual();
    }

    private async void OnRefineStroke(byte[] coverage, double radius)
    {
        SyncBackgroundState();
        if (_bgBusy || _bgMask == null || _bgOriginal == null || !ReferenceEquals(Surface.Image, _bgResult)
            || coverage.Length != _bgMask.Length)
        {
            BrushLayer.ClearStroke();
            if (!_bgBusy) ShowToast(Tr.TheBackgroundEffectWasUndone);
            return;
        }
        _bgBusy = true;
        BrushLayer.Busy = true;
        var original = _bgOriginal;
        var mask = _bgMask;
        bool toBg = BrushLayer.ToBackground;
        try
        {
            bool protect = BrushLayer.Protect;
            var previous = _protect;
            bool clearProtection = toBg && _bgMode == "Blur" && previous != null;
            var updated = await Task.Run(() =>
            {
                byte[] target = protect ? previous ?? new byte[mask.Length] : mask;
                byte[] changed = radius > 0
                    ? BackgroundRemover.RefineStroke(original, target, coverage, toBg, radius)
                    : (byte[])target.Clone();
                byte[]? kept = clearProtection ? (byte[])previous!.Clone() : previous;
                for (int i = 0; i < coverage.Length; i++)
                {
                    if (radius == 0) changed[i] = toBg ? Math.Min(changed[i], (byte)(255-coverage[i])) : Math.Max(changed[i], coverage[i]);
                    if (clearProtection) kept![i] = Math.Min(kept[i], (byte)(255-coverage[i]));
                }
                return (Mask: protect ? mask : changed, Protect: protect ? changed : kept);
            });
            if (!ReferenceEquals(Surface.Image, _bgResult)) { BrushLayer.ClearStroke(); return; }
            _bgMask = updated.Mask;
            _protect = updated.Protect;
        }
        catch (Exception)
        {
            BrushLayer.ClearStroke();
            ShowToast(Tr.RefineError);
            return;
        }
        finally
        {
            _bgBusy = false;
            BrushLayer.Busy = false;
        }
        _bgSession = new object(); // every stroke is its own undo step
        BrushLayer.Busy = true;
        await ApplyBackgroundAsync(false);
        BrushLayer.Busy = false;
        BrushLayer.ClearStroke();
    }

    private Border BgSwatch(Brush brush, int id)
    {
        bool sel = _bgReplace == id;
        var sw = new Border
        {
            Width = 28, Height = 22, Margin = new Thickness(3), CornerRadius = new CornerRadius(5), Cursor = Cursors.Hand, Background = brush,
            BorderBrush = sel ? Brushes.White : new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), BorderThickness = new Thickness(sel ? 2 : 1),
        };
        sw.MouseEnter += (_, _) => { if (id != _bgReplace) PreviewReplace(id); else EndReplacePreview(); };
        sw.MouseLeave += (_, _) => EndReplacePreview();
        sw.MouseLeftButtonUp += async (_, _) =>
        {
            _bgReplace = id;
            await ApplyBackgroundAsync(true);
            HideReplacePreviewNow(); // the real result is in place underneath: no flicker
        };
        return sw;
    }

    // ───────────────────────────── Replace: hover preview ─────────────────────────────

    private readonly Dictionary<int, BitmapSource> _replacePreviews = new();
    private object? _previewKey;
    private int _previewToken;

    /// <summary>Shows what "Replace" with this gradient would look like, over the image, without applying it.</summary>
    private async void PreviewReplace(int id)
    {
        SyncBackgroundState();
        if (_bgBusy || _bgMask == null || _bgOriginal == null || !ReferenceEquals(Surface.Image, _bgResult)) return;
        // Previews belong to one image + mask; anything new starts a fresh cache.
        if (!ReferenceEquals(_previewKey, _bgMask)) { _replacePreviews.Clear(); _previewKey = _bgMask; }
        int token = ++_previewToken;
        if (!_replacePreviews.TryGetValue(id, out var bmp))
        {
            var original = _bgOriginal;
            var mask = _bgMask;
            var backdrop = BackgroundRemover.RenderBackground(Beautify.MakeBrush(id), original.PixelWidth, original.PixelHeight);
            int shift = _shift, feather = _feather;
            bmp = await Task.Run(() => BackgroundRemover.ReplaceBackground(original,
                BackgroundRemover.Edges(mask, original.PixelWidth, shift, feather), backdrop));
            if (token != _previewToken) return;
            _replacePreviews[id] = bmp; // the mouse has moved on
        }
        BgPreview.Clip = Surface.Clip;
        BgPreview.Source = bmp;
        BgPreview.Visibility = Visibility.Visible;
        BgPreview.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private void EndReplacePreview()
    {
        ++_previewToken;
        if (BgPreview.Visibility != Visibility.Visible) return;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160));
        fade.Completed += (_, _) => { if (BgPreview.Opacity < 0.01) BgPreview.Visibility = Visibility.Collapsed; };
        BgPreview.BeginAnimation(OpacityProperty, fade);
    }

    private void HideReplacePreviewNow()
    {
        ++_previewToken;
        BgPreview.BeginAnimation(OpacityProperty, null);
        BgPreview.Opacity = 0;
        BgPreview.Visibility = Visibility.Collapsed;
    }

    private bool _skipSetup;
    private async void DownloadModel()
    {
        if (_bgDownload != null || _bgBusy) return;
        _bgDownload = new System.Threading.CancellationTokenSource();
        HideBgPanel();
        ShowDownload();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        long lastUi = -1000;
        var progress = new Progress<BackgroundRemover.DownloadProgress>(pr =>
        {
            if (!pr.Verifying && pr.Done < pr.Total && clock.ElapsedMilliseconds - lastUi < 80) return; // ~12 updates / s
            lastUi = clock.ElapsedMilliseconds;
            UpdateDownload(pr, clock.Elapsed.TotalSeconds);
        });
        string? error = null;
        try
        {
            await Task.Run(() => BackgroundRemover.SetupAsync(progress, _bgDownload.Token));
        }
        catch (OperationCanceledException) { error = Tr.SetupCancelled; }
        catch (InvalidDataException ex) { error = ex.Message; }
        catch (Exception) { error = Tr.SetupError; }
        _bgDownload.Dispose();
        _bgDownload = null;
        HideBusy();
        if (!IsVisible) return;
        if (error == null && Surface.Image != null)
        {
            // Ready: show what it does straight away with a background blur.
            ShowToast(Tr.BackgroundMagicIsReady);
            if (_bgMode == "Original") _bgMode = "Blur";
            _bgSession = new object();
            await ApplyBackgroundAsync(true);
            // Leave the options open so it's obvious the effect can still be tuned or changed.
            if (!IsVisible) return;
            BuildBgPanel(null);
            ShowPanel(BgFloat, BgButton);
            return;
        }
        _skipSetup = false;
        BuildBgPanel(error);
        ShowPanel(BgFloat, BgButton);
    }

    private void DownloadCancel_Click(object sender, RoutedEventArgs e) => _bgDownload?.Cancel();

    private void ShowDownload()
    {
        BusySpinner.Visibility = Visibility.Collapsed;
        DownloadBox.Visibility = Visibility.Visible;
        BusyText.BeginAnimation(OpacityProperty, null);
        BusyText.Opacity = 1;
        BusyText.Text = Tr.PreparingBackgroundTools;
        BusySub.Text = Tr.OneTimeSetupWorksOffline;
        DownloadFill.Width = 0;
        DownloadPercent.Text = "0%";
        DownloadStats.Text = Tr.Connecting;
        BusyLayer.Visibility = Visibility.Visible;
        BusyLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        DownloadShimmer.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-90, 330, TimeSpan.FromSeconds(1.4)) { RepeatBehavior = RepeatBehavior.Forever });
    }

    private void UpdateDownload(BackgroundRemover.DownloadProgress pr, double seconds)
    {
        if (_bgDownload == null) return;
        BusyText.Text = pr.Feature;
        BusySub.Text = pr.Verifying ? Tr.CheckingEverythingIsReady : Tr.AddingThisImprovementToSnapMark;
        double f = pr.Total > 0 ? Math.Clamp(pr.Done / (double)pr.Total, 0, 1) : 0;
        DownloadFill.BeginAnimation(WidthProperty, new DoubleAnimation(320 * f, TimeSpan.FromMilliseconds(120)));
        DownloadPercent.Text = $"{f * 100:0}%";
        if (pr.Verifying) { DownloadStats.Text = Tr.FinishingThisStep; return; }
        double mb = pr.Done / 1000000.0, totalMb = pr.Total / 1000000.0, speed = seconds > 0.3 ? mb / seconds : 0;
        string eta = speed > 0.05 ? EtaText((totalMb - mb) / speed) : "";
        DownloadStats.Text = $"{mb:0} {(Tr.Spanish ? "de" : "of")} {totalMb:0} MB" + (eta.Length > 0 ? $"  ·  {eta}" : "");
    }

    private static string EtaText(double s) =>
        s < 1.5 ? Tr.AlmostDone :
        Tr.Spanish ? (s < 60 ? $"quedan unos {Math.Ceiling(s)} s" : $"quedan unos {Math.Ceiling(s / 60)} min") :
        s < 60 ? $"about {Math.Ceiling(s)} s left" : $"about {Math.Ceiling(s / 60)} min left";

    private bool _bgPending, _bgPendingRebuild;

    private async void ApplyBackground(bool rebuild = true) => await ApplyBackgroundAsync(rebuild);

    /// <summary>
    /// Runs the AI (first time) and composes the effect off the UI thread, with the busy overlay over the image.
    /// Requests arriving while busy (slider drags, mode clicks) are merged and run once at the end.
    /// </summary>
    private async Task ApplyBackgroundAsync(bool rebuild)
    {
        if (Surface.Image == null) return;
        if (_bgBusy) { _bgPending = true; _bgPendingRebuild |= rebuild; return; }
        CommitText();

        SyncBackgroundState();
        // A new starting point if the image changed since our last result (crop, undo, new image…).
        if (!ReferenceEquals(Surface.Image, _bgResult) || _bgOriginal == null)
        {
            _bgOriginal = Surface.Image;
            _bgMask = _protect = null;
            _focus = null;
            _bgSession = new object();
        }

        if (_bgMode == "Original")
        {
            _bgResult = _bgOriginal;
            if (!ReferenceEquals(Surface.Image, _bgOriginal)) Surface.ReplaceBase(_bgOriginal, _bgSession);
            AfterBackgroundChange(rebuild);
            return;
        }

        var start = Surface.Image;
        var session = _bgSession;
        var original = _bgOriginal;
        string mode = _bgMode;
        bool needMask = _bgMask == null;
        _bgBusy = true;
        if (needMask) { ShowBusy(mode, 0); BuildBgPanel(Tr.DetectingTheSubject); }
        else if (rebuild) ShowBusy(mode, 250); // only if composing takes a moment (large images)

        try
        {
            var mask = _bgMask ?? await BackgroundRemover.ComputeMaskAsync(original);
            var state = new BackgroundState(original, mask, _protect, mode, _bgBlur, _bgReplace, _feather, _shift, UseSmartDepth, _amount, _focus);
            BitmapSource? backdrop = mode == "Replace"
                ? BackgroundRemover.RenderBackground(Beautify.MakeBrush(_bgReplace),
                    original.PixelWidth, original.PixelHeight)
                : null;
            var result = await Task.Run(() =>
            {
                var matte = BackgroundRemover.Edges(mask, original.PixelWidth, state.Shift, state.Feather, mode == "Blur" ? state.Protect : null);
                return mode switch
                {
                    "Remove" => BackgroundRemover.RemoveBackground(original, matte),
                    "Blur" => BackgroundRemover.BlurBackground(original, matte, state.Blur,
                        state.Smart ? BackgroundRemover.DepthMap(original) : null, state.Amount, state.Focus, mask),
                    _ => BackgroundRemover.ReplaceBackground(original, matte, backdrop!),
                };
            });

            // Undo / crop / another image while we were working: drop this result.
            if (ReferenceEquals(Surface.Image, start))
            {
                _bgMask = mask;
                _bgResult = result;
                _bgStates.Add(result, state);
                Surface.ReplaceBase(result, session);
            }
        }
        catch (Exception)
        {
            _bgBusy = false;
            _bgPending = false;
            HideBusy();
            BuildBgPanel(Tr.AnalysisError);
            return;
        }

        _bgBusy = false;
        HideBusy();
        AfterBackgroundChange(rebuild || needMask);
        if (_bgPending)
        {
            bool again = _bgPendingRebuild;
            _bgPending = _bgPendingRebuild = false;
            await ApplyBackgroundAsync(again);
        }
    }

    // ───────────────────────────── Busy overlay ─────────────────────────────

    private static string[] GetBusyLines() => new[]
    {
        Tr.FindingSubject,
        Tr.MovingBackground,
        Tr.TracingEveryStrandOfHair,
        Tr.AnalyzingDetails,
        Tr.SeparatingSubject,
        Tr.PolishingTheEdges,
        Tr.Finishing,
    };

    private System.Windows.Threading.DispatcherTimer? _busyLines, _busyDelay;
    private int _busyLine;

    private void ShowBusy(string mode, int delayMs)
    {
        _busyDelay?.Stop();
        if (delayMs > 0)
        {
            _busyDelay = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delayMs) };
            _busyDelay.Tick += (_, _) => { _busyDelay?.Stop(); _busyDelay = null; if (_bgBusy) ShowBusy(mode, 0); };
            _busyDelay.Start();
            return;
        }

        BusySpinner.Visibility = Visibility.Visible;
        DownloadBox.Visibility = Visibility.Collapsed;
        BusySub.Text = Tr.LocalProcessing;
        BusyText.Text = mode switch
        {
            "Object" => Tr.FindingTheObject,
            "Blur" when UseSmartDepth => Tr.AdjustingDepthOfField,
            "Blur" => Tr.BlurringTheBackground,
            "Remove" => Tr.CuttingOutTheSubject,
            _ => Tr.SettingUpANewBackdrop,
        };
        BusyText.Opacity = 1;
        var lines = GetBusyLines();
        _busyLine = Random.Shared.Next(lines.Length);
        BusyLayer.Visibility = Visibility.Visible;
        BusyLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        BusyRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever });
        var pulse = new DoubleAnimation(0.35, 1, TimeSpan.FromSeconds(0.8)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
        BusyPulse.BeginAnimation(OpacityProperty, pulse);

        _busyLines?.Stop();
        _busyLines = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2.4) };
        _busyLines.Tick += (_, _) =>
        {
            // Cross-fade to the next friendly line.
            var fadeOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
            fadeOut.Completed += (_, _) =>
            {
                BusyText.Text = lines[_busyLine++ % lines.Length];
                BusyText.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)));
            };
            BusyText.BeginAnimation(OpacityProperty, fadeOut);
        };
        if (mode != "Object" && !(mode == "Blur" && UseSmartDepth)) _busyLines.Start();
    }

    private void HideBusy()
    {
        _busyDelay?.Stop();
        _busyDelay = null;
        _busyLines?.Stop();
        _busyLines = null;
        if (BusyLayer.Visibility != Visibility.Visible) return;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(320)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
        fade.Completed += (_, _) =>
        {
            if (_bgBusy) return; // shown again meanwhile
            BusyLayer.Visibility = Visibility.Collapsed;
            BusyRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            BusyPulse.BeginAnimation(OpacityProperty, null);
            DownloadShimmer.BeginAnimation(TranslateTransform.XProperty, null);
        };
        BusyLayer.BeginAnimation(OpacityProperty, fade);
    }

    private void AfterBackgroundChange(bool rebuild)
    {
        ApplyBeautyPreview();
        if (rebuild) BuildBgPanel(null);
    }

    private static Color ParseColor(string s)
    {
        try { return (Color)ColorConverter.ConvertFromString(s); }
        catch { return Color.FromRgb(0xEF, 0x44, 0x44); }
    }
}
