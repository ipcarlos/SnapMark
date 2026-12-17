using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SnapMark.Core;

public sealed record FontOption(string Name, bool Mono, FontFamily Family);

/// <summary>Google Fonts bundled in the exe (Assets/Fonts, SIL OFL / Apache 2.0) plus a few Windows fonts when installed.</summary>
public static class FontCatalog
{
    private static List<FontOption>? _all;

    public static IReadOnlyList<FontOption> All => _all ??= Build();

    private static List<FontOption> Build()
    {
        var baseUri = new Uri("pack://application:,,,/SnapMark;component/");
        FontOption Embedded(string name, bool mono) => new(name, mono, new FontFamily(baseUri, "./Assets/Fonts/#" + name));
        var installed = new HashSet<string>(Fonts.SystemFontFamilies.Select(f => f.Source), StringComparer.OrdinalIgnoreCase);
        var list = new List<FontOption>
        {
            Embedded("JetBrains Mono", true), Embedded("Fira Code", true), Embedded("Source Code Pro", true),
            Embedded("IBM Plex Mono", true), Embedded("Roboto Mono", true),
        };
        foreach (var sys in new[] { "Cascadia Code", "Consolas" })
            if (installed.Contains(sys)) list.Add(new(sys, true, new FontFamily(sys)));
        list.Add(Embedded("Inter", false));
        list.Add(Embedded("Atkinson Hyperlegible", false));
        list.Add(Embedded("Plus Jakarta Sans", false));
        list.Add(Embedded("Montserrat", false));
        return list;
    }

    public static FontOption Get(string? name, bool mono) =>
        All.FirstOrDefault(f => f.Name == name) ?? All.First(f => f.Mono == mono);
}

public sealed class CardTheme
{
    public Color Background, Bar, Border, Foreground, LineNumber, Title;
    public Dictionary<Tok, (Color Color, bool Italic, bool Bold)> Tokens = new();

    private static Color C(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    /// <summary>One Dark–inspired.</summary>
    public static readonly CardTheme Dark = new()
    {
        Background = C(0x1F2229), Bar = C(0x262A32), Border = Color.FromArgb(0x26, 255, 255, 255), Foreground = C(0xD7DAE0),
        LineNumber = C(0x5C6370), Title = C(0x9DA5B4),
        Tokens =
        {
            [Tok.Keyword] = (C(0xC678DD), false, false), [Tok.Type] = (C(0xE5C07B), false, false), [Tok.Function] = (C(0x61AFEF), false, false),
            [Tok.String] = (C(0x98C379), false, false), [Tok.Number] = (C(0xD19A66), false, false), [Tok.Comment] = (C(0x7F848E), true, false),
            [Tok.Operator] = (C(0x56B6C2), false, false), [Tok.Variable] = (C(0xE06C75), false, false), [Tok.Tag] = (C(0xE06C75), false, false),
            [Tok.Attribute] = (C(0xD19A66), false, false), [Tok.Property] = (C(0xE06C75), false, false), [Tok.Constant] = (C(0xD19A66), false, false),
            [Tok.Meta] = (C(0x56B6C2), false, false), [Tok.Punct] = (C(0xABB2BF), false, false), [Tok.Heading] = (C(0xE06C75), false, true),
            [Tok.Emphasis] = (C(0xC678DD), true, false),
        },
    };

    /// <summary>GitHub Light–inspired.</summary>
    public static readonly CardTheme Light = new()
    {
        Background = C(0xFFFFFF), Bar = C(0xF3F4F6), Border = Color.FromArgb(0x1F, 0, 0, 0), Foreground = C(0x24292F),
        LineNumber = C(0xA0A7B0), Title = C(0x57606A),
        Tokens =
        {
            [Tok.Keyword] = (C(0xCF222E), false, false), [Tok.Type] = (C(0x953800), false, false), [Tok.Function] = (C(0x8250DF), false, false),
            [Tok.String] = (C(0x0A3069), false, false), [Tok.Number] = (C(0x0550AE), false, false), [Tok.Comment] = (C(0x6E7781), true, false),
            [Tok.Operator] = (C(0xCF222E), false, false), [Tok.Variable] = (C(0x953800), false, false), [Tok.Tag] = (C(0x116329), false, false),
            [Tok.Attribute] = (C(0x0550AE), false, false), [Tok.Property] = (C(0x0550AE), false, false), [Tok.Constant] = (C(0x0550AE), false, false),
            [Tok.Meta] = (C(0x8250DF), false, false), [Tok.Punct] = (C(0x24292F), false, false), [Tok.Heading] = (C(0x0550AE), false, true),
            [Tok.Emphasis] = (C(0x24292F), true, false),
        },
    };
}

/// <summary>What to draw: already formatted text plus the look.</summary>
public sealed class CardModel
{
    public string Text = "";
    public bool IsCode;
    public CodeLanguage Language = CodeLanguages.Plain;
    public string Title = "";
    public string? Placeholder;
    public TextBeautySettings S = new();
}

/// <summary>Builds the framed "window" visual used both for the live preview and the exported image.</summary>
public static class TextCard
{
    private static readonly Color[] Lights = { Color.FromRgb(0xFF, 0x5F, 0x57), Color.FromRgb(0xFE, 0xBC, 0x2E), Color.FromRgb(0x28, 0xC8, 0x40) };

    /// <param name="titleEditor">Preview only: an editable box placed centred in the window bar instead of static text.</param>
    public static FrameworkElement Build(CardModel m, FrameworkElement? titleEditor = null)
    {
        var s = m.S;
        var theme = s.Dark ? CardTheme.Dark : CardTheme.Light;
        double radius = Math.Max(0, s.Radius);
        var font = FontCatalog.Get(m.IsCode ? s.CodeFont : s.TextFont, m.IsCode);
        double size = m.IsCode ? s.CodeSize : s.TextSize;
        double lineHeight = Math.Round(size * (m.IsCode ? s.CodeLineHeight : s.TextLineHeight));

        // ── Content
        FrameworkElement content;
        if (m.Placeholder != null)
        {
            content = new TextBlock
            {
                Text = m.Placeholder, FontFamily = font.Family, FontSize = size, Opacity = 0.45,
                Foreground = new SolidColorBrush(theme.Foreground), Margin = new Thickness(m.IsCode ? 0 : 0, 0, 0, 0),
            };
        }
        else if (m.IsCode)
        {
            var code = NewBlock(font.Family, size, lineHeight, theme.Foreground);
            code.TextWrapping = TextWrapping.NoWrap;
            int lines = FillCode(code, m.Text, m.Language, theme);
            if (s.LineNumbers)
            {
                var nums = NewBlock(font.Family, size, lineHeight, theme.LineNumber);
                nums.TextAlignment = TextAlignment.Right;
                nums.Text = string.Join("\n", Enumerable.Range(1, lines));
                nums.Margin = new Thickness(0, 0, Math.Round(size * 1.4), 0);
                nums.MinWidth = Math.Round(size * 1.2);
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetColumn(code, 1);
                grid.Children.Add(nums);
                grid.Children.Add(code);
                content = grid;
            }
            else content = code;
        }
        else
        {
            var tb = NewBlock(font.Family, size, lineHeight, theme.Foreground);
            tb.Text = m.Text;
            tb.TextWrapping = TextWrapping.Wrap;
            tb.MaxWidth = Math.Max(200, s.TextWidth);
            tb.TextAlignment = s.TextAlign switch { "Center" => TextAlignment.Center, "Right" => TextAlignment.Right, "Justify" => TextAlignment.Justify, _ => TextAlignment.Left };
            content = tb;
        }

        double padX = m.IsCode ? Math.Round(Math.Max(20, size * 1.6)) : Math.Round(Math.Max(28, size * 1.6));
        double padY = m.IsCode ? Math.Round(Math.Max(18, size * 1.3)) : Math.Round(Math.Max(24, size * 1.4));
        var body = new Border { Padding = new Thickness(padX, s.WindowBar ? padY * 0.75 : padY, padX, padY), Child = content };

        var dock = new DockPanel { LastChildFill = true };
        if (s.WindowBar)
        {
            var bar = BuildBar(m, theme, radius, titleEditor);
            DockPanel.SetDock(bar, Dock.Top);
            dock.Children.Add(bar);
        }
        dock.Children.Add(body);

        var card = new Border
        {
            Background = new SolidColorBrush(theme.Background), CornerRadius = new CornerRadius(radius),
            BorderBrush = new SolidColorBrush(theme.Border), BorderThickness = new Thickness(1),
            Child = dock, MinWidth = s.WindowBar ? 280 : 0,
        };

        var inner = new Grid();
        if (s.Shadow)
            inner.Children.Add(new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(radius), Effect = Beautify.MakeShadow(), Margin = new Thickness(1) });
        inner.Children.Add(card);

        var outer = new Border
        {
            Padding = new Thickness(Math.Round(Math.Max(0, s.Padding))),
            Background = s.Transparent || s.Background < 0 ? Brushes.Transparent : Beautify.MakeBrush(s.Background),
            Child = inner, UseLayoutRounding = true, SnapsToDevicePixels = true,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        TextOptions.SetTextFormattingMode(outer, TextFormattingMode.Ideal);
        return outer;
    }

    private static TextBlock NewBlock(FontFamily family, double size, double lineHeight, Color fg) => new()
    {
        FontFamily = family, FontSize = size, LineHeight = lineHeight, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        Foreground = new SolidColorBrush(fg),
    };

    private static FrameworkElement BuildBar(CardModel m, CardTheme theme, double radius, FrameworkElement? titleEditor)
    {
        var lights = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(16, 0, 0, 0) };
        foreach (var c in Lights)
            lights.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 12, Height = 12, Margin = new Thickness(0, 0, 8, 0), Fill = new SolidColorBrush(c),
                Stroke = new SolidColorBrush(Color.FromArgb(0x22, 0, 0, 0)), StrokeThickness = 0.5,
            });

        FrameworkElement title;
        if (titleEditor != null)
        {
            Detach(titleEditor);
            title = titleEditor;
        }
        else
        {
            title = new TextBlock
            {
                Text = m.Title, FontFamily = FontCatalog.Get("Inter", false).Family, FontSize = 13,
                Foreground = new SolidColorBrush(theme.Title), TextTrimming = TextTrimming.CharacterEllipsis,
            };
        }
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.VerticalAlignment = VerticalAlignment.Center;
        // Keep the title clear of the traffic lights.
        title.Margin = new Thickness(76, 0, 76, 0);

        var grid = new Grid { Height = 38 };
        grid.Children.Add(lights);
        grid.Children.Add(title);
        return new Border
        {
            Background = new SolidColorBrush(theme.Bar), CornerRadius = new CornerRadius(radius, radius, 0, 0),
            BorderBrush = new SolidColorBrush(theme.Border), BorderThickness = new Thickness(0, 0, 0, 1), Child = grid,
        };
    }

    private static void Detach(FrameworkElement e)
    {
        switch (e.Parent)
        {
            case Panel p: p.Children.Remove(e); break;
            case Decorator d: d.Child = null; break;
            case ContentControl c: c.Content = null; break;
        }
    }

    /// <summary>Adds coloured runs to <paramref name="tb"/>; returns the number of lines.</summary>
    private static int FillCode(TextBlock tb, string text, CodeLanguage lang, CardTheme theme)
    {
        var brushes = new Dictionary<Tok, Brush>();
        Brush BrushFor(Tok k)
        {
            if (!brushes.TryGetValue(k, out var b))
            {
                b = new SolidColorBrush(theme.Tokens.TryGetValue(k, out var t) ? t.Color : theme.Foreground);
                b.Freeze();
                brushes[k] = b;
            }
            return b;
        }

        int lines = 1;
        foreach (var t in SyntaxHighlighter.Tokenize(text, lang))
        {
            if (t.Length <= 0 || t.Start >= text.Length) continue;
            var piece = text.Substring(t.Start, Math.Min(t.Length, text.Length - t.Start));
            var parts = piece.Split('\n');
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0) { tb.Inlines.Add(new LineBreak()); lines++; }
                if (parts[i].Length == 0) continue;
                var run = new Run(parts[i]);
                if (t.Kind != Tok.Plain)
                {
                    run.Foreground = BrushFor(t.Kind);
                    if (theme.Tokens.TryGetValue(t.Kind, out var st))
                    {
                        if (st.Italic) run.FontStyle = FontStyles.Italic;
                        if (st.Bold) run.FontWeight = FontWeights.Bold;
                    }
                }
                tb.Inlines.Add(run);
            }
        }
        return lines;
    }

    /// <summary>Renders the card at <paramref name="scale"/>× and returns it tagged as 96 DPI so every viewer shows real pixels.</summary>
    public static BitmapSource Render(CardModel m, int scale, out int usedScale)
    {
        var visual = Build(m);
        visual.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = visual.DesiredSize;
        visual.Arrange(new Rect(size));
        visual.UpdateLayout();

        // Keep huge snippets within a sane bitmap size (~120 MP) by lowering the scale.
        usedScale = Math.Max(1, scale);
        while (usedScale > 1 && size.Width * size.Height * usedScale * usedScale > 120e6) usedScale--;
        int w = Math.Max(1, (int)Math.Ceiling(size.Width * usedScale)), h = Math.Max(1, (int)Math.Ceiling(size.Height * usedScale));
        if ((double)w * h > 200e6) throw new InvalidOperationException("The text is too long to render as an image.");

        var rtb = new RenderTargetBitmap(w, h, 96.0 * usedScale, 96.0 * usedScale, PixelFormats.Pbgra32);
        rtb.Render(visual);
        if (usedScale == 1) { rtb.Freeze(); return rtb; }

        int stride = w * 4;
        var px = new byte[stride * h];
        rtb.CopyPixels(px, stride, 0);
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, stride);
        bmp.Freeze();
        return bmp;
    }
}
