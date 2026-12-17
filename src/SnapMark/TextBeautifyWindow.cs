using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SnapMark.Core;
using SnapMark.Overlay;
using SnapMark.UI;

namespace SnapMark;

/// <summary>
/// "Beautify text": paste text or code and turn it into a framed image (macOS-style window, syntax
/// highlighting, fonts, themes, background). Detects code vs prose and the language automatically.
/// </summary>
public sealed class TextBeautifyWindow : Window
{
    private enum Mode { Auto, Code, Text }

    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A));
    private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));
    private static readonly Brush FieldBg = new SolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x2C));
    private static readonly Brush FieldBorder = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3A));

    private readonly TextBeautySettings _s = App.Settings.TextBeauty;
    private readonly TextBox _source;
    private readonly TextBox _title;
    private readonly TextBlock _titlePlaceholder;
    private readonly Grid _titleHost;
    private readonly Viewbox _previewBox;
    private readonly TextBlock _detectText, _sizeText, _toastText;
    private readonly Border _toast;
    private readonly DispatcherTimer _debounce;

    private Mode _mode = Mode.Auto;
    private CodeLanguage? _langOverride;
    private CodeLanguages.Detection _detection = new(false, CodeLanguages.Plain);
    private bool _syncing = true; // true while the sidebar is built so initial slider values don't write settings
    private CodeLanguage? _titleLang;

    // Sidebar pieces that change with the mode
    private readonly StackPanel _codeOptions = new(), _textOptions = new();
    private Action<int>? _setModeUi, _setIndentUi, _setAlignUi, _setThemeUi, _setScaleUi;
    private Action<bool>? _setTransparentUi;
    private Action<string>? _setLangText, _setFontText;
    private Slider? _sizeSlider, _lineSlider;
    private WrapPanel? _swatches;

    public TextBeautifyWindow(string? initialText = null)
    {
        Title = $"{Tr.BeautifyText} · {App.AppTitle}";
        Width = 1240; MinWidth = 900; MinHeight = 560;
        // Tall enough for the whole sidebar without scrolling when the screen allows it (1080p and up).
        Height = Math.Min(990, SystemParameters.WorkArea.Height - 20);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
        Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xE8, 0xE8));
        FontFamily = (FontFamily)FindResource("UiFont");
        UseLayoutRounding = true;
        AllowDrop = true;

        // ── Persistent editors (they survive preview rebuilds so focus and caret are kept)
        _source = new TextBox
        {
            Style = (Style)FindResource("AreaBox"),
            FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New"), FontSize = 13,
        };
        _source.TextChanged += (_, _) => { _debounce!.Stop(); _debounce.Start(); };

        _title = new TextBox
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), MinWidth = 60,
            FontSize = 13, TextAlignment = TextAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center,
            FontFamily = FontCatalog.Get("Inter", false).Family, MaxLength = 120,
            ToolTip = Tr.FileNameTooltip,
        };
        _titlePlaceholder = new TextBlock { Text = Tr.Untitled, FontSize = 13, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontFamily = _title.FontFamily };
        _titleHost = new Grid { Cursor = Cursors.IBeam };
        _titleHost.Children.Add(_title);
        _titleHost.Children.Add(_titlePlaceholder);
        _title.TextChanged += (_, _) =>
        {
            _titlePlaceholder.Visibility = _title.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            // Only rebuild when the file extension changes the language; the box already shows the text.
            var lang = CodeLanguages.FromFileName(_title.Text);
            if (lang != _titleLang) { _titleLang = lang; Refresh(); }
        };
        _title.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Escape) { Keyboard.ClearFocus(); FocusManager.SetFocusedElement(this, this); e.Handled = true; } };

        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        _debounce.Tick += (_, _) => { _debounce.Stop(); Detect(); Refresh(); };

        // ── Layout: sidebar | (toolbar / preview / source)
        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var sidebar = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x26)), BorderBrush = (Brush)FindResource("Stroke"), BorderThickness = new Thickness(0, 0, 1, 0),
            Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = BuildSidebar(), Focusable = false },
        };
        root.Children.Add(sidebar);

        var main = new Grid();
        Grid.SetColumn(main, 1);
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 160 });
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(190), MinHeight = 90 });
        root.Children.Add(main);

        // Toolbar
        _detectText = new TextBlock { Foreground = Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        var toolbar = new DockPanel { LastChildFill = false };
        void FillToolbar()
        {
            if (_detectText.Parent is Panel old) old.Children.Remove(_detectText);
            toolbar.Children.Clear();
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(IconTextButton(Tr.Paste, "M9,4 L15,4 L15,7 L9,7 Z M7,5.5 L5,5.5 L5,21 L19,21 L19,5.5 L17,5.5", Tr.ReplaceWithTheClipboardText, PasteReplace));
            left.Children.Add(IconTextButton(Tr.Clear, "M5,7 L19,7 M10,7 L10,4.5 L14,4.5 L14,7 M7,7 L8,20 L16,20 L17,7", Tr.ClearTheText, () => { _source.Clear(); _source.Focus(); }));
            left.Children.Add(_detectText);
            DockPanel.SetDock(left, Dock.Left);
            toolbar.Children.Add(left);

            var right = new StackPanel { Orientation = Orientation.Horizontal };
            right.Children.Add(IconButton("M4,20 L5,15.5 L16,4.5 L19.5,8 L8.5,19 Z M13.5,7 L17,10.5", Tr.AnnotateTooltip, OpenInEditor));
            right.Children.Add(IconButton("M9,4 L15,4 M10,4 L10,10 L7,13 L17,13 L14,10 L14,4 M12,13 L12,20", Tr.PinToScreenCtrlP, Pin));
            right.Children.Add(IconButton("M12,3.5 L12,15 M7.5,10.5 L12,15 L16.5,10.5 M4.5,15.5 L4.5,19.5 L19.5,19.5 L19.5,15.5", Tr.SaveAsCtrlS, Save));
            right.Children.Add(IconButton("M12,16 V3 M7,8 L12,3 L17,8 M4,15 V20 H20 V15", Tr.UploadImgur, () =>
            {
                if (RenderImage() is { } image) new ImgurWindow(this, image).ShowDialog();
            }));
            var copyContent = new StackPanel { Orientation = Orientation.Horizontal };
            copyContent.Children.Add(new GlyphIcon { Width = 16, Height = 16, Data = Geometry.Parse("M9,9 L20,9 L20,20 L9,20 Z M15,5 L15,4 L4,4 L4,15 L5,15") });
            copyContent.Children.Add(new TextBlock { Text = Tr.CopyImage, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            var copy = new Button { Style = (Style)FindResource("PrimaryButton"), Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(12, 7, 12, 7), Content = copyContent, ToolTip = Tr.CopyImageTooltip, Focusable = false };
            copy.Click += (_, _) => CopyImage();
            right.Children.Add(copy);
            DockPanel.SetDock(right, Dock.Right);
            toolbar.Children.Add(right);
        }
        FillToolbar();
        main.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B)), BorderBrush = (Brush)FindResource("Stroke"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(8, 5, 8, 5), Child = toolbar });

        // Preview on a checkerboard (shows transparency)
        _previewBox = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(28) };
        _sizeText = new TextBlock { Foreground = Muted, FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 12, 8) };
        Typography.SetNumeralAlignment(_sizeText, FontNumeralAlignment.Tabular);
        _toastText = new TextBlock { Foreground = Brushes.White, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        var toastRow = new StackPanel { Orientation = Orientation.Horizontal };
        toastRow.Children.Add(new GlyphIcon { Width = 16, Height = 16, Foreground = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E)), Data = Geometry.Parse("M5,12.5 L10,17.5 L19,7") });
        toastRow.Children.Add(_toastText);
        _toast = new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 22),
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x2C, 0x2C, 0x2C)), BorderBrush = (Brush)FindResource("Stroke"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 8, 14, 8), Opacity = 0, IsHitTestVisible = false, Child = toastRow,
        };
        var preview = new Grid { Background = Checkerboard(), ClipToBounds = true };
        preview.Children.Add(_previewBox);
        preview.Children.Add(_sizeText);
        preview.Children.Add(_toast);
        Grid.SetRow(preview, 1);
        main.Children.Add(preview);

        var splitter = new GridSplitter { Height = 6, HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x26)), Cursor = Cursors.SizeNS, Focusable = false };
        Grid.SetRow(splitter, 2);
        main.Children.Add(splitter);

        var sourcePanel = new DockPanel { Margin = new Thickness(10, 4, 10, 10) };
        var sourceHeader = new DockPanel { Margin = new Thickness(2, 0, 2, 6) };
        void FillSourceHeader()
        {
            sourceHeader.Children.Clear();
            sourceHeader.Children.Add(new TextBlock { Text = Tr.Source, FontSize = 12, FontWeight = FontWeights.SemiBold });
            sourceHeader.Children.Add(new TextBlock { Text = Tr.SourceHint, FontSize = 11.5, Foreground = Muted, Margin = new Thickness(10, 0, 0, 0) });
        }
        FillSourceHeader();
        DockPanel.SetDock(sourceHeader, Dock.Top);
        sourcePanel.Children.Add(sourceHeader);
        sourcePanel.Children.Add(_source);
        var sourceBorder = new Border { Background = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x22)), Child = sourcePanel };
        Grid.SetRow(sourceBorder, 3);
        main.Children.Add(sourceBorder);

        Content = root;
        Languages.OnChange(this, () =>
        {
            Title = $"{Tr.BeautifyText} · {App.AppTitle}";
            _title.ToolTip = Tr.FileNameTooltip;
            _titlePlaceholder.Text = Tr.Untitled;
            FillToolbar();
            FillSourceHeader();
            _syncing = true;
            ((StackPanel)_codeOptions.Parent).Children.Remove(_codeOptions);
            ((StackPanel)_textOptions.Parent).Children.Remove(_textOptions);
            _codeOptions.Children.Clear();
            _textOptions.Children.Clear();
            ((ScrollViewer)sidebar.Child).Content = BuildSidebar();
            SyncSidebar();
            Refresh();
        });

        SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
        Closing += (_, _) => App.Settings.Save();
        Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.UnicodeText) is string t) SetSource(t);
            else if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) LoadFile(files[0]);
            e.Handled = true;
        };
        DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.UnicodeText) || e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };

        _syncing = false;
        if (_s.Background < 0) { _s.Background = 0; _s.Transparent = true; _setTransparentUi?.Invoke(true); BuildSwatches(); }
        SyncSidebar();
        var text = initialText ?? ClipboardText();
        if (!string.IsNullOrEmpty(text)) SetSource(text);
        else { Detect(); Refresh(); }
        Loaded += (_, _) => { if (_source.Text.Length == 0) _source.Focus(); };
    }

    // ───────────────────────────── Content ─────────────────────────────

    internal static string? ClipboardText()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
        catch { return null; }
    }

    private void SetSource(string text)
    {
        _source.Text = text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        _source.CaretIndex = 0;
        _source.ScrollToHome();
        _debounce.Stop();
        Detect();
        Refresh();
    }

    private void PasteReplace()
    {
        var t = ClipboardText();
        if (string.IsNullOrEmpty(t)) { ShowToast(Tr.ClipboardEmpty); return; }
        SetSource(t);
        ShowToast(_detection.IsCode ? $"{(Tr.Spanish ? "Código pegado ·" : "Code pasted ·")} {LanguageLabel(_detection.Language)}" : Tr.PastedLooksLikeText);
    }

    private void LoadFile(string path)
    {
        try
        {
            if (new FileInfo(path).Length > 2_000_000) { ShowToast(Tr.FileTooLarge); return; }
            SetSource(File.ReadAllText(path));
            _title.Text = Path.GetFileName(path);
        }
        catch (Exception ex) { ShowToast(Tr.CouldNotOpen + ex.Message); }
    }

    private void Detect()
    {
        _detection = CodeLanguages.Detect(_source.Text);
        UpdateDetectUi();
    }

    private bool IsCode => _mode switch { Mode.Code => true, Mode.Text => false, _ => _detection.IsCode };

    private static string LanguageLabel(CodeLanguage language) =>
        language.Kind == LangKind.Plain && Tr.Spanish ? "Texto sin formato" : language.Name;

    private CodeLanguage EffectiveLanguage =>
        _langOverride ?? CodeLanguages.FromFileName(_title.Text) ?? _detection.Language;

    private CardModel Model(bool forExport)
    {
        bool code = IsCode;
        var lang = code ? EffectiveLanguage : CodeLanguages.Plain;
        string raw = _source.Text;
        string text = code
            ? CodeFormatter.Format(raw, lang, _s.Indent)
            : CodeFormatter.ExpandTabs(CodeFormatter.TrimBlankLines(raw.Replace("\r\n", "\n")), 4);
        return new CardModel
        {
            Text = text, IsCode = code, Language = lang, Title = _title.Text.Trim(), S = _s,
            Placeholder = !forExport && text.Trim().Length == 0 ? (code ? Tr.PasteSomeCodeCtrlV : Tr.PasteOrTypeSomeText) : null,
        };
    }

    private void Refresh()
    {
        if (_previewBox == null) return;
        var m = Model(false);
        var theme = _s.Dark ? CardTheme.Dark : CardTheme.Light;
        _title.Foreground = new SolidColorBrush(theme.Title);
        _title.CaretBrush = _title.Foreground;
        _titlePlaceholder.Foreground = new SolidColorBrush(Color.FromArgb(0x80, theme.Title.R, theme.Title.G, theme.Title.B));
        // Re-parenting the title box drops its keyboard focus: put it back where it was.
        bool titleFocused = _title.IsKeyboardFocusWithin;
        int caret = _title.CaretIndex;
        var card = TextCard.Build(m, _s.WindowBar ? _titleHost : null);
        card.SizeChanged += (_, _) => UpdateSizeText();
        _cardBrush = null;
        if (card is Border outer && outer.Background is LinearGradientBrush lg)
            outer.Background = _cardBrush = lg.Clone(); // unfrozen, so hover previews can animate it
        _previewBox.Child = card;
        if (titleFocused && _s.WindowBar)
            Dispatcher.BeginInvoke(() => { _title.Focus(); _title.CaretIndex = caret; }, DispatcherPriority.Input);
        _codeOptions.Visibility = m.IsCode ? Visibility.Visible : Visibility.Collapsed;
        _textOptions.Visibility = m.IsCode ? Visibility.Collapsed : Visibility.Visible;
        SyncFontUi();
        UpdateDetectUi();
    }

    private void UpdateSizeText()
    {
        if (_previewBox.Child is not FrameworkElement fe || fe.ActualWidth <= 0) { _sizeText.Text = ""; return; }
        _sizeText.Text = $"{Math.Ceiling(fe.ActualWidth * _s.Scale)} × {Math.Ceiling(fe.ActualHeight * _s.Scale)} px  ·  {_s.Scale}x";
    }

    private void UpdateDetectUi()
    {
        if (_detectText == null) return;
        if (_source.Text.Trim().Length == 0) _detectText.Text = "";
        else if (_mode == Mode.Auto) _detectText.Text = _detection.IsCode ? $"{(Tr.Spanish ? "Código detectado" : "Detected: code")} · {LanguageLabel(EffectiveLanguage)}" : Tr.DetectedText;
        else _detectText.Text = IsCode ? $"{Tr.Code} · {LanguageLabel(EffectiveLanguage)}" : Tr.Text;
        string auto = $"{Tr.AutoDetect} ({(_detection.IsCode || _mode == Mode.Code ? LanguageLabel(CodeLanguages.FromFileName(_title.Text) ?? _detection.Language) : "—")})";
        _setLangText?.Invoke(_langOverride == null ? auto : LanguageLabel(_langOverride));
    }

    // ───────────────────────────── Output ─────────────────────────────

    private BitmapSource? RenderImage()
    {
        var m = Model(true);
        if (m.Text.Trim().Length == 0) { ShowToast(Tr.PasteFirst); return null; }
        try
        {
            var img = TextCard.Render(m, _s.Scale, out int used);
            if (used != _s.Scale) ShowToast(Tr.Spanish ? $"Texto extenso · imagen generada a {used}x" : $"Very long text: rendered at {used}x");
            return img;
        }
        catch (Exception ex)
        {
            ShowToast(ex.Message);
            return null;
        }
    }

    private string SuggestedName()
    {
        var t = _title.Text.Trim();
        if (t.Length == 0) return "";
        foreach (var c in Path.GetInvalidFileNameChars()) t = t.Replace(c, '_');
        return t;
    }

    private void CopyImage()
    {
        if (RenderImage() is not { } img) return;
        ShowToast(Output.CopyImage(img) ? Tr.ImageCopiedToClipboard : Tr.ClipboardIsBusyTryAgain);
    }

    private void Save()
    {
        if (RenderImage() is not { } img) return;
        App.Settings.Save();
        var file = Output.SaveWithDialog(this, img, SuggestedName());
        if (file != null) ShowToast($"{(Tr.Spanish ? "Guardado" : "Saved")}  {Path.GetFileName(file)}");
    }

    private void Pin()
    {
        if (RenderImage() is { } img) new PinWindow(img, null).Show();
    }

    private void OpenInEditor()
    {
        if (RenderImage() is { } img) App.Current.OpenEditor(img, null, null, null);
    }

    private void ShowToast(string text)
    {
        _toastText.Text = text;
        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new SplineDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(167)), new KeySpline(0, 0, 0, 1)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1900))));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(2067))));
        _toast.BeginAnimation(OpacityProperty, anim);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool inText = _source.IsKeyboardFocusWithin || _title.IsKeyboardFocusWithin;
        var tb = _source.IsKeyboardFocusWithin ? _source : _title.IsKeyboardFocusWithin ? _title : null;
        if (ctrl && e.Key == Key.V && !inText) { PasteReplace(); e.Handled = true; }
        else if (ctrl && e.Key == Key.C && (tb == null || tb.SelectionLength == 0)) { CopyImage(); e.Handled = true; }
        else if (ctrl && e.Key == Key.S) { Save(); e.Handled = true; }
        else if (ctrl && e.Key == Key.P) { Pin(); e.Handled = true; }
        else if (ctrl && e.Key == Key.E) { OpenInEditor(); e.Handled = true; }
        base.OnPreviewKeyDown(e);
    }

    // ───────────────────────────── Sidebar ─────────────────────────────

    private UIElement BuildSidebar()
    {
        var p = new StackPanel { Margin = new Thickness(18, 16, 18, 20) };
        p.Children.Add(new TextBlock { Text = Tr.BeautifyText, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 2) });
        p.Children.Add(new TextBlock { Text = Tr.TextDesignSubtitle, FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });

        p.Children.Add(Header(Tr.Content));
        p.Children.Add(Segmented(new[] { "Auto", Tr.Code, Tr.Text }, (int)_mode, i => { _mode = (Mode)i; Refresh(); }, out _setModeUi));

        // Code options
        _codeOptions.Children.Add(Header(Tr.ProgrammingLanguage));
        _codeOptions.Children.Add(DropDown(LanguageItems, out _setLangText, EndLanguagePreview));
        _codeOptions.Children.Add(Header(Tr.Indentation));
        _codeOptions.Children.Add(Segmented(new[] { Tr.Keep, Tr.Option2Spaces, Tr.Option4Spaces }, IndentIndex(), i => { _s.Indent = i switch { 1 => 2, 2 => 4, _ => 0 }; Refresh(); }, out _setIndentUi));
        _codeOptions.Children.Add(Check(Tr.LineNumbers, () => _s.LineNumbers, v => _s.LineNumbers = v, new Thickness(0, 10, 0, 0)));
        p.Children.Add(_codeOptions);

        // Text options
        _textOptions.Children.Add(Header(Tr.Alignment));
        _textOptions.Children.Add(Segmented(new[] { Tr.Left, Tr.Center, Tr.Right, Tr.Justify }, AlignIndex(), i => { _s.TextAlign = new[] { "Left", "Center", "Right", "Justify" }[i]; Refresh(); }, out _setAlignUi));
        _textOptions.Children.Add(SliderRow(Tr.Width, 300, 1400, _s.TextWidth, 10, v => $"{v:0}", v => _s.TextWidth = v, out _));
        p.Children.Add(_textOptions);

        p.Children.Add(Header(Tr.Typography));
        p.Children.Add(DropDown(FontItems, out _setFontText, EndFontPreview));
        p.Children.Add(SliderRow(Tr.Size, 10, 48, 0, 1, v => $"{v:0} px", v => { if (IsCode) _s.CodeSize = v; else _s.TextSize = v; }, out _sizeSlider));
        p.Children.Add(SliderRow(Tr.LineHeight, 100, 240, 0, 5, v => $"{v / 100:0.00}", v => { if (IsCode) _s.CodeLineHeight = v / 100; else _s.TextLineHeight = v / 100; }, out _lineSlider));

        p.Children.Add(Header(Tr.Theme));
        p.Children.Add(Segmented(new[] { Tr.Dark, Tr.Light }, _s.Dark ? 0 : 1, i => { _s.Dark = i == 0; Refresh(); }, out _setThemeUi));

        p.Children.Add(Header(Tr.Window));
                var bar = Check(Tr.MacOSWindowBar, () => _s.WindowBar, v => _s.WindowBar = v, new Thickness(0));
        bar.ToolTip = Tr.TitleTooltip;
        p.Children.Add(bar);
        p.Children.Add(SliderRow(Tr.Corners, 0, 32, _s.Radius, 1, v => $"{v:0}", v => _s.Radius = v, out _));
        p.Children.Add(Check(Tr.Shadow, () => _s.Shadow, v => _s.Shadow = v, new Thickness(0, 6, 0, 0)));

        p.Children.Add(Header(Tr.Background));
        _swatches = new WrapPanel { Margin = new Thickness(-3, 0, -3, 8) };
        BuildSwatches();
        p.Children.Add(_swatches);
        var transparent = Check(Tr.Transparent, () => _s.Transparent, v => { _s.Transparent = v; BuildSwatches(); }, new Thickness(0, 2, 0, 6));
        _setTransparentUi = v => transparent.IsChecked = v;
        p.Children.Add(transparent);
        p.Children.Add(SliderRow(Tr.Padding, 0, 200, _s.Padding, 1, v => $"{v:0}", v => _s.Padding = v, out _));

        p.Children.Add(Header(Tr.ExportSize));
        var scale = Segmented(new[] { "1x", "2x", "3x" }, Math.Clamp(_s.Scale, 1, 3) - 1, i => { _s.Scale = i + 1; UpdateSizeText(); }, out _setScaleUi);
        scale.ToolTip = Tr.ExportScaleTooltip;
        p.Children.Add(scale);
        return p;
    }

    private int IndentIndex() => _s.Indent switch { 2 => 1, 4 => 2, _ => 0 };
    private int AlignIndex() => Math.Max(0, Array.IndexOf(new[] { "Left", "Center", "Right", "Justify" }, _s.TextAlign));

    private void SyncSidebar()
    {
        _setModeUi?.Invoke((int)_mode);
        _setIndentUi?.Invoke(IndentIndex());
        _setAlignUi?.Invoke(AlignIndex());
        _setThemeUi?.Invoke(_s.Dark ? 0 : 1);
        _setScaleUi?.Invoke(Math.Clamp(_s.Scale, 1, 3) - 1);
        SyncFontUi();
    }

    /// <summary>Font, size and line height are kept per mode (mono for code, proportional for text).</summary>
    private void SyncFontUi()
    {
        bool code = IsCode;
        _syncing = true;
        _setFontText?.Invoke(FontCatalog.Get(code ? _s.CodeFont : _s.TextFont, code).Name);
        if (_sizeSlider != null) _sizeSlider.Value = code ? _s.CodeSize : _s.TextSize;
        if (_lineSlider != null) _lineSlider.Value = Math.Round((code ? _s.CodeLineHeight : _s.TextLineHeight) * 100);
        _syncing = false;
    }

    private (CodeLanguage? Lang, Mode Mode)? _langBeforePreview;

    private IEnumerable<(string Label, FontFamily? Font, bool Header, Action? Pick, Action? Hover)> LanguageItems()
    {
        // Hovering a language previews its highlighting; closing the list without picking restores the previous one.
        _langBeforePreview = (_langOverride, _mode);
        yield return (Tr.AutoDetect, null, false, () => { _langBeforePreview = null; _langOverride = null; Refresh(); }, () => PreviewLanguage(null));
        foreach (var l in CodeLanguages.All)
        {
            var lang = l;
            yield return (LanguageLabel(l), null, false, () =>
            {
                _langBeforePreview = null;
                _langOverride = lang;
                if (_mode == Mode.Auto && !_detection.IsCode) _mode = Mode.Code;
                _setModeUi?.Invoke((int)_mode);
                Refresh();
            }, () => PreviewLanguage(lang));
        }
    }

    private void PreviewLanguage(CodeLanguage? lang)
    {
        if (_langBeforePreview is not { } before) return;
        var mode = lang != null && before.Mode == Mode.Auto && !_detection.IsCode ? Mode.Code : before.Mode;
        if (_langOverride == lang && _mode == mode) return;
        _langOverride = lang;
        _mode = mode;
        Refresh();
    }

    private void EndLanguagePreview()
    {
        if (_langBeforePreview is { } before && (_langOverride != before.Lang || _mode != before.Mode))
        {
            _langOverride = before.Lang;
            _mode = before.Mode;
            Refresh();
        }
        _langBeforePreview = null;
    }

    private string? _fontBeforePreview;

    private IEnumerable<(string Label, FontFamily? Font, bool Header, Action? Pick, Action? Hover)> FontItems()
    {
        // Hovering a font previews it live; closing the list without picking restores the previous one.
        _fontBeforePreview = CurrentFont;
        yield return (Tr.Monospace, null, true, null, null);
        foreach (var f in FontCatalog.All.Where(f => f.Mono)) yield return FontItem(f);
        yield return (Tr.Proportional, null, true, null, null);
        foreach (var f in FontCatalog.All.Where(f => !f.Mono)) yield return FontItem(f);
    }

    private string CurrentFont
    {
        get => IsCode ? _s.CodeFont : _s.TextFont;
        set { if (IsCode) _s.CodeFont = value; else _s.TextFont = value; }
    }

    private (string, FontFamily?, bool, Action?, Action?) FontItem(FontOption f) =>
        (f.Name, f.Family, false,
         () => { _fontBeforePreview = null; CurrentFont = f.Name; Refresh(); },
         () => { if (CurrentFont != f.Name) { CurrentFont = f.Name; Refresh(); } });

    /// <summary>Font list closed without a pick: undo the hover preview.</summary>
    private void EndFontPreview()
    {
        if (_fontBeforePreview is { } before && CurrentFont != before) { CurrentFont = before; Refresh(); }
        _fontBeforePreview = null;
    }

    /// <summary>Same 6 × 4 grid as the image Beautify panel; hovering previews the gradient on the card.</summary>
    private void BuildSwatches()
    {
        if (_swatches == null) return;
        _swatches.Children.Clear();
        _swatches.Opacity = _s.Transparent ? 0.45 : 1;
        var idle = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255));
        for (int i = 0; i < Beautify.Presets.Length; i++)
        {
            int idx = i;
            bool selected = !_s.Transparent && i == _s.Background;
            var sw = new Border
            {
                Width = 36, Height = 26, Margin = new Thickness(3), CornerRadius = new CornerRadius(6), Cursor = Cursors.Hand,
                Background = Beautify.MakeBrush(i), ToolTip = Tr.Preset(Beautify.Presets[i].Name),
                BorderBrush = selected ? Brushes.White : idle, BorderThickness = new Thickness(selected ? 2 : 1),
            };
            sw.MouseEnter += (_, _) => { sw.BorderBrush = Brushes.White; if (!_s.Transparent) AnimateCardBackground(idx); };
            sw.MouseLeave += (_, _) =>
            {
                if (!(idx == _s.Background && !_s.Transparent)) sw.BorderBrush = idle;
                if (!_s.Transparent) AnimateCardBackground(_s.Background);
            };
            sw.MouseLeftButtonUp += (_, _) =>
            {
                _s.Background = idx;
                _s.Transparent = false;
                _setTransparentUi?.Invoke(false);
                BuildSwatches();
                Refresh();
            };
            _swatches.Children.Add(sw);
        }
    }

    private LinearGradientBrush? _cardBrush;

    /// <summary>Cross-fades the background behind the card to a preset (hover preview / back to the chosen one).</summary>
    private void AnimateCardBackground(int preset)
    {
        if (_cardBrush == null) return;
        var (_, from, to) = Beautify.Presets[Math.Clamp(preset, 0, Beautify.Presets.Length - 1)];
        var d = TimeSpan.FromMilliseconds(220);
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        _cardBrush.GradientStops[0].BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(from, d) { EasingFunction = ease });
        _cardBrush.GradientStops[1].BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(to, d) { EasingFunction = ease });
    }

    // ───────────────────────────── Small UI helpers ─────────────────────────────

    private static TextBlock Header(string text) => new()
    {
        Text = text.ToUpperInvariant(), FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB4)), Margin = new Thickness(0, 14, 0, 6),
    };

    private Button IconButton(string icon, string tip, Action act)
    {
        var b = new Button { Style = (Style)FindResource("IconButton"), ToolTip = tip, Content = new GlyphIcon { Data = Geometry.Parse(icon) } };
        b.Click += (_, _) => act();
        return b;
    }

    private Button IconTextButton(string text, string icon, string tip, Action act)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new GlyphIcon { Data = Geometry.Parse(icon), Width = 16, Height = 16 });
        row.Children.Add(new TextBlock { Text = text, Margin = new Thickness(6, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 });
        var b = new Button { Style = (Style)FindResource("IconButton"), ToolTip = tip, Content = row };
        b.Click += (_, _) => act();
        return b;
    }

    private CheckBox Check(string text, Func<bool> get, Action<bool> set, Thickness margin)
    {
        var cb = new CheckBox { Content = text, Foreground = Brushes.White, IsChecked = get(), Margin = margin, Focusable = false };
        cb.Checked += (_, _) => { set(true); Refresh(); };
        cb.Unchecked += (_, _) => { set(false); Refresh(); };
        return cb;
    }

    /// <summary>Row of mutually exclusive pills; <paramref name="setUi"/> changes the selection without firing.</summary>
    private FrameworkElement Segmented(string[] options, int selected, Action<int> changed, out Action<int> setUi)
    {
        var grid = new UniformGrid { Rows = 1 };
        var items = new List<Border>();
        void Paint(int sel)
        {
            for (int i = 0; i < items.Count; i++)
            {
                items[i].Background = i == sel ? Accent : Brushes.Transparent;
                ((TextBlock)items[i].Child).Foreground = i == sel ? Brushes.White : new SolidColorBrush(Color.FromRgb(0xCF, 0xCF, 0xCF));
            }
        }
        for (int i = 0; i < options.Length; i++)
        {
            int idx = i;
            var item = new Border
            {
                CornerRadius = new CornerRadius(4), Padding = new Thickness(4, 5, 4, 5), Cursor = Cursors.Hand, Background = Brushes.Transparent,
                Child = new TextBlock { Text = options[i], FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center },
            };
            item.MouseLeftButtonUp += (_, _) => { Paint(idx); changed(idx); };
            items.Add(item);
            grid.Children.Add(item);
        }
        Paint(selected);
        setUi = Paint;
        return new Border { Background = FieldBg, BorderBrush = FieldBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(2), Child = grid };
    }

    private FrameworkElement SliderRow(string label, double min, double max, double value, double step, Func<double, string> fmt, Action<double> set, out Slider? slider)
    {
        var row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        var name = new TextBlock { Text = label, Width = 74, FontSize = 12, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center };
        var val = new TextBlock { Width = 48, TextAlignment = TextAlignment.Right, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        Typography.SetNumeralAlignment(val, FontNumeralAlignment.Tabular);
        DockPanel.SetDock(name, Dock.Left);
        DockPanel.SetDock(val, Dock.Right);
        var s = new Slider { Style = (Style)FindResource("FluentSlider"), Minimum = min, Maximum = max, TickFrequency = step, Margin = new Thickness(4, 0, 6, 0) };
        s.ValueChanged += (_, e) =>
        {
            val.Text = fmt(e.NewValue);
            if (_syncing) return;
            set(e.NewValue);
            Refresh();
        };
        s.Value = Math.Clamp(value, min, max);
        val.Text = fmt(s.Value);
        s.PreviewMouseWheel += (_, e) => { s.Value = Math.Clamp(s.Value + Math.Sign(e.Delta) * step, min, max); e.Handled = true; };
        row.Children.Add(name);
        row.Children.Add(val);
        row.Children.Add(s);
        slider = s;
        return row;
    }

    /// <summary>Dark drop-down: a field-looking button that opens a scrollable list in a popup.</summary>
    private FrameworkElement DropDown(Func<IEnumerable<(string Label, FontFamily? Font, bool Header, Action? Pick, Action? Hover)>> items, out Action<string> setText, Action? closed = null)
    {
        var text = new TextBlock { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var chevron = new GlyphIcon { Width = 14, Height = 14, Foreground = Muted, Data = Geometry.Parse("M6,9 L12,15 L18,9") };
        DockPanel.SetDock(chevron, Dock.Right);
        var dock = new DockPanel();
        dock.Children.Add(chevron);
        dock.Children.Add(text);
        var field = new Border
        {
            Background = FieldBg, BorderBrush = FieldBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 7, 8, 7), Cursor = Cursors.Hand, Child = dock,
        };
        field.MouseEnter += (_, _) => field.BorderBrush = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55));
        field.MouseLeave += (_, _) => field.BorderBrush = FieldBorder;

        var list = new StackPanel();
        var popup = new Popup
        {
            PlacementTarget = field, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade,
            Child = new Border
            {
                Style = (Style)FindResource("PopupPanel"), Padding = new Thickness(4),
                Child = new ScrollViewer { MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list },
            },
        };
        DateTime closedAt = default;
        popup.Closed += (_, _) => { closedAt = DateTime.Now; closed?.Invoke(); };
        field.MouseLeftButtonUp += (_, _) =>
        {
            if ((DateTime.Now - closedAt).TotalMilliseconds < 250) return;
            list.Children.Clear();
            list.Width = Math.Max(200, field.ActualWidth - 10);
            foreach (var it in items())
            {
                if (it.Header)
                {
                    list.Children.Add(new TextBlock { Text = it.Label.ToUpperInvariant(), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = Muted, Margin = new Thickness(8, 8, 8, 4) });
                    continue;
                }
                bool current = it.Label == text.Text || (it.Label == Tr.AutoDetect && text.Text.StartsWith(Tr.AutoDetect));
                var row = new Border
                {
                    CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 6, 8, 6), Cursor = Cursors.Hand,
                    Background = current ? new SolidColorBrush(Color.FromArgb(0x40, 0x3B, 0x82, 0xF6)) : Brushes.Transparent,
                    Child = new TextBlock { Text = it.Label, FontSize = it.Font != null ? 14 : 12.5, FontFamily = it.Font ?? FontFamily, Foreground = Brushes.White },
                };
                var bg = row.Background;
                var hover = it.Hover;
                row.MouseEnter += (_, _) => { row.Background = new SolidColorBrush(Color.FromArgb(0x18, 255, 255, 255)); hover?.Invoke(); };
                row.MouseLeave += (_, _) => row.Background = bg;
                var pick = it.Pick;
                row.MouseLeftButtonUp += (_, _) => { pick?.Invoke(); popup.IsOpen = false; };
                list.Children.Add(row);
            }
            popup.IsOpen = true;
        };
        setText = s => text.Text = s;

        var host = new Grid();
        host.Children.Add(field);
        host.Children.Add(popup);
        return host;
    }

    private static Brush Checkerboard()
    {
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x1B, 0x1B, 0x1B)), null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
        var dark = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x22));
        g.Children.Add(new GeometryDrawing(dark, null, new RectangleGeometry(new Rect(0, 0, 8, 8))));
        g.Children.Add(new GeometryDrawing(dark, null, new RectangleGeometry(new Rect(8, 8, 8, 8))));
        var b = new DrawingBrush(g) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 16, 16), ViewportUnits = BrushMappingMode.Absolute };
        b.Freeze();
        return b;
    }
}
