using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnapMark.Core;

namespace SnapMark.Editor;

/// <summary>
/// Draws the screenshot plus annotations (1 unit = 1 image pixel) and handles all mouse interaction:
/// drawing, selecting, moving, resizing, rotating, plus snapshot-based undo/redo.
/// </summary>
public sealed class AnnotationSurface : FrameworkElement
{
    public const double TextPad = 4;
    private const double MinSize = 4;
    private static readonly Typeface TextFace = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    public static FontFamily TextFont => TextFace.FontFamily;
    private static readonly Typeface StepFace = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Color AccentColor = Color.FromRgb(0x3B, 0x82, 0xF6);

    private enum DragMode { None, Create, Move, Resize, Rotate, P1, P2, Bend }

    /// <summary>Undo state: the base image (changes with crop) and the annotations.</summary>
    private sealed record State(BitmapSource Image, List<Annotation> Items);

    private readonly Stack<State> _undo = new();
    private readonly Stack<State> _redo = new();

    private DragMode _drag;
    private Point _down;
    private int _hx, _hy;
    private Annotation? _orig;
    private List<Annotation>? _origs; // the whole selection, when moving
    private State? _snapshot;
    private bool _changed;
    private List<Point>? _penAbs;

    private State? _textSnapshot;
    private Annotation? _textOriginal;
    private bool _textIsNew;

    public BitmapSource? Image { get; private set; }
    public List<Annotation> Items { get; } = new();
    private readonly List<Annotation> _selection = new();
    /// <summary>Every selected item; the last one is <see cref="Selected"/>.</summary>
    public IReadOnlyList<Annotation> Selection => _selection;
    /// <summary>The primary (last) selected item. Setting it replaces the whole selection.</summary>
    public Annotation? Selected
    {
        get => _selection.Count > 0 ? _selection[^1] : null;
        private set
        {
            _selection.Clear();
            if (value != null) _selection.Add(value);
        }
    }
    public Annotation? EditingText { get; private set; }

    public ToolKind Tool { get; set; } = ToolKind.Arrow;
    public Color CurrentColor { get; set; } = Colors.Red;
    public double CurrentStroke { get; set; } = 3;
    public double CurrentFontSize { get; set; } = 13;
    /// <summary>Border for new shapes / text (0 = none) and its colour.</summary>
    public double CurrentOutline { get; set; }
    public Color CurrentOutlineColor { get; set; } = Colors.White;

    private double _zoom = 1;
    public double Zoom
    {
        get => _zoom;
        set { _zoom = value; InvalidateVisual(); }
    }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public event Action? SelectionChanged;
    public event Action? HistoryChanged;
    public event Action<Annotation>? TextEditRequested;
    public event Action? ImageChanged;
    public event Action? CropChanged;

    public AnnotationSurface()
    {
        Focusable = true;
        FocusVisualStyle = null;
        SnapsToDevicePixels = true;
    }

    public void SetImage(BitmapSource image)
    {
        bool changed = Image != null;
        Image = image;
        HasTransparency = ImageTools.HasTransparency(image);
        Width = image.PixelWidth;
        Height = image.PixelHeight;
        _fx.Clear();
        CropRect = null;
        InvalidateVisual();
        if (changed) ImageChanged?.Invoke();
    }

    public const double DefaultStrength = 10;
    public double BlurStrength { get; set; } = DefaultStrength;
    public double PixelateStrength { get; set; } = 12;
    public double SpotlightStrength { get; set; } = 24;

    /// <summary>Per blur/pixelate annotation: processed bitmap of what lies beneath it, keyed by a content hash.</summary>
    private readonly Dictionary<Annotation, (int Key, BitmapSource Bmp, Rect Region)> _fx = new();
    private bool _styleSession; // a slider drag over the current selection is a single undo step
    private object? _baseSession;

    /// <summary>The base image has transparent pixels (opened PNG, removed background).</summary>
    public bool HasTransparency { get; private set; }

    /// <summary>
    /// Replaces the base image keeping the annotations (background removal / blur / replace).
    /// Consecutive calls with the same session object form a single undo step (e.g. dragging a slider).
    /// </summary>
    public void ReplaceBase(BitmapSource image, object session)
    {
        if (!ReferenceEquals(_baseSession, session))
        {
            PushUndo(Snapshot());
            _baseSession = session;
        }
        SetImage(image);
    }

    private static readonly Brush Checker = MakeChecker();

    private static Brush MakeChecker()
    {
        var g = new GeometryGroup();
        g.Children.Add(new RectangleGeometry(new Rect(0, 0, 8, 8)));
        g.Children.Add(new RectangleGeometry(new Rect(8, 8, 8, 8)));
        var d = new DrawingGroup();
        d.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)), null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
        d.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0xD9, 0xD9, 0xD9)), null, g));
        var b = new DrawingBrush(d) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 16, 16), ViewportUnits = BrushMappingMode.Absolute };
        b.Freeze();
        return b;
    }

    // ───────────────────────────── History ─────────────────────────────

    private State Snapshot() => new(Image!, Items.Select(i => i.Clone()).ToList());

    private void PushUndo(State snapshot)
    {
        _baseSession = null;
        _styleSession = false;
        IsDirty = true;
        _undo.Push(snapshot);
        _redo.Clear();
        HistoryChanged?.Invoke();
    }

    public void Undo()
    {
        if (_undo.Count == 0 || _drag != DragMode.None) return;
        _redo.Push(Snapshot());
        Restore(_undo.Pop());
    }

    public void Redo()
    {
        if (_redo.Count == 0 || _drag != DragMode.None) return;
        _undo.Push(Snapshot());
        Restore(_redo.Pop());
    }

    private void Restore(State state)
    {
        IsDirty = true;
        if (!ReferenceEquals(state.Image, Image)) SetImage(state.Image);
        Items.Clear();
        Items.AddRange(state.Items);
        Select(null);
        HistoryChanged?.Invoke();
        InvalidateVisual();
    }

    // ───────────────────────────── Commands ─────────────────────────────

    public void Select(Annotation? a)
    {
        if (ReferenceEquals(Selected, a) && _selection.Count <= 1) return;
        _styleSession = false;
        Selected = a;
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Ctrl + click: adds the item to the selection, or takes it out.</summary>
    private void ToggleSelect(Annotation a)
    {
        _styleSession = false;
        if (!_selection.Remove(a)) _selection.Add(a);
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Copies of the selected items, in drawing order.</summary>
    public List<Annotation> CopySelection() => Items.Where(_selection.Contains).Select(i => i.Clone()).ToList();

    /// <summary>Adds copies of the items shifted by <paramref name="offset"/> and leaves them selected. One undo step.</summary>
    public void Paste(IReadOnlyList<Annotation> items, Vector offset)
    {
        if (Image == null || items.Count == 0 || _drag != DragMode.None) return;
        var area = Rect.Empty;
        foreach (var i in items) area.Union(i.IsLineLike ? new Rect(i.P1, i.P2) : i.Bounds);
        var mid = new Point(area.X + area.Width / 2, area.Y + area.Height / 2) + offset;
        // Copied from a bigger image (or pasted many times): bring it back into view.
        if (!new Rect(0, 0, Image.PixelWidth, Image.PixelHeight).Contains(mid))
            offset += new Point(Image.PixelWidth / 2.0, Image.PixelHeight / 2.0) - mid;

        PushUndo(Snapshot());
        int step = Items.Where(i => i.Kind == ToolKind.Step).Select(i => i.Number).DefaultIfEmpty(0).Max();
        _selection.Clear();
        foreach (var i in items)
        {
            var a = i.Clone();
            MoveFrom(a, i, offset);
            if (a.Kind == ToolKind.Step) a.Number = ++step;
            Items.Add(a);
            _selection.Add(a);
        }
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    private static void MoveFrom(Annotation a, Annotation origin, Vector d)
    {
        if (a.IsLineLike) { a.P1 = origin.P1 + d; a.P2 = origin.P2 + d; a.C = origin.C + d; }
        else a.Bounds = Rect.Offset(origin.Bounds, d);
    }

    /// <summary>The next style change is a new undo step (called on every mouse press, so one drag = one step).</summary>
    public void EndStyleStep() => _styleSession = false;

    private void BeginStyleStep()
    {
        if (_styleSession) return;
        PushUndo(Snapshot());
        _styleSession = true;
    }

    public void DeleteSelected()
    {
        if (Selected == null) return;
        PushUndo(Snapshot());
        Items.RemoveAll(_selection.Contains);
        Select(null);
    }

    public void Nudge(double dx, double dy)
    {
        if (Selected == null) return;
        PushUndo(Snapshot());
        foreach (var a in _selection) MoveFrom(a, a, new Vector(dx, dy));
        InvalidateVisual();
    }

    private Color? _previewColor, _previewOutline;
    private double _previewOutlineWidth;

    /// <summary>Shows the selection in another colour without changing it (no undo step, never exported); null = stop.</summary>
    public void PreviewColor(Color? c)
    {
        _previewColor = c;
        InvalidateVisual();
    }

    /// <param name="width">Border width to show on items that have none yet (0 = leave them without).</param>
    public void PreviewOutlineColor(Color? c, double width = 0)
    {
        _previewOutline = c;
        _previewOutlineWidth = width;
        InvalidateVisual();
    }

    private Annotation Previewed(Annotation a)
    {
        bool color = _previewColor != null && a.HasColor, outline = _previewOutline != null && a.HasOutline;
        if (!(color || outline) || !_selection.Contains(a)) return a;
        var p = a.Clone();
        if (color) p.Color = _previewColor!.Value;
        if (outline)
        {
            p.OutlineColor = _previewOutline!.Value;
            if (p.OutlineWidth <= 0) p.OutlineWidth = _previewOutlineWidth;
        }
        return p;
    }

    public void ApplyColor(Color c)
    {
        CurrentColor = c;
        if (EditingText != null) { EditingText.Color = c; return; }
        var targets = _selection.Where(a => a.HasColor && a.Color != c).ToList();
        if (targets.Count == 0) return;
        BeginStyleStep();
        foreach (var a in targets) a.Color = c;
        InvalidateVisual();
    }

    public void ApplyStroke(double w)
    {
        CurrentStroke = w;
        var targets = _selection.Where(a => a.HasStroke && a.Stroke != w).ToList();
        if (targets.Count == 0) return;
        BeginStyleStep();
        foreach (var a in targets) a.Stroke = w;
        InvalidateVisual();
    }

    /// <summary>Border width of the selected shape / text (0 = none). A slider drag is a single undo step.</summary>
    /// <remarks>
    /// With a selection (or a text being typed) only those items change; with nothing selected it becomes the border
    /// of what is drawn next. A border never "leaks" from one item to the next on its own.
    /// </remarks>
    public void ApplyOutline(double width)
    {
        if (EditingText != null) { EditingText.OutlineWidth = width; InvalidateVisual(); return; }
        if (!_selection.Any(a => a.HasOutline)) { CurrentOutline = width; return; }
        var targets = _selection.Where(a => a.HasOutline && a.OutlineWidth != width).ToList();
        if (targets.Count == 0) return;
        BeginStyleStep();
        foreach (var a in targets) a.OutlineWidth = width;
        InvalidateVisual();
    }

    public void ApplyOutlineColor(Color c)
    {
        if (EditingText != null) { EditingText.OutlineColor = c; InvalidateVisual(); return; }
        if (!_selection.Any(a => a.HasOutline)) { CurrentOutlineColor = c; return; }
        var targets = _selection.Where(a => a.HasOutline && a.OutlineColor != c).ToList();
        if (targets.Count == 0) return;
        BeginStyleStep();
        foreach (var a in targets) a.OutlineColor = c;
        InvalidateVisual();
    }

    /// <summary>Changes the intensity of the selected blur/pixelate. A slider drag is a single undo step.</summary>
    public void ApplyStrength(double value)
    {
        var targets = _selection.Where(a => a.HasStrength && a.Strength != value).ToList();
        if (targets.Count == 0) return;
        BeginStyleStep();
        foreach (var a in targets) a.Strength = value;
        if (targets.Any(a => a.Kind == ToolKind.Spotlight))
            foreach (var s in Items.Where(i => i.Kind == ToolKind.Spotlight)) s.Strength = value;
        InvalidateVisual();
    }

    public void ApplyFontSize(double size)
    {
        CurrentFontSize = size;
        if (EditingText != null) { EditingText.FontSize = size; return; }
        var targets = _selection.Where(a => a.HasFontSize && a.FontSize != size).ToList();
        if (targets.Count == 0) return;
        BeginStyleStep();
        foreach (var a in targets)
        {
            a.FontSize = size;
            if (a.Kind == ToolKind.Text) UpdateTextBounds(a);
            else SetStepBounds(a, a.Center);
        }
        InvalidateVisual();
    }

    // ───────────────────────────── Text editing ─────────────────────────────

    public static FormattedText MakeText(Annotation a) => new(
        string.IsNullOrEmpty(a.Text) ? " " : a.Text,
        CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, TextFace, Math.Max(1, a.FontSize),
        new SolidColorBrush(a.Color), 1.0);

    private static void SetStepBounds(Annotation a, Point center)
    {
        double d = Annotation.StepDiameter(a.FontSize);
        a.Bounds = new Rect(center.X - d / 2, center.Y - d / 2, d, d);
    }

    /// <summary>Loads annotations (e.g. from history) without creating an undo step.</summary>
    public void LoadAnnotations(IEnumerable<Annotation> items)
    {
        Items.Clear();
        Items.AddRange(items);
        _undo.Clear();
        _redo.Clear();
        Select(null);
        HistoryChanged?.Invoke();
        InvalidateVisual();
    }

    public bool IsDirty { get; private set; }

    public static void UpdateTextBounds(Annotation a)
    {
        var ft = MakeText(a);
        a.Bounds = new Rect(a.Bounds.X, a.Bounds.Y, ft.WidthIncludingTrailingWhitespace + TextPad * 2, ft.Height + TextPad * 2);
    }

    public void EditText(Annotation a) => RequestTextEdit(a, false);

    private void RequestTextEdit(Annotation a, bool isNew)
    {
        _textSnapshot = Snapshot();
        _textOriginal = a.Clone();
        _textIsNew = isNew;
        EditingText = a;
        Select(isNew ? null : a);
        InvalidateVisual();
        TextEditRequested?.Invoke(a);
    }

    public void EndTextEdit(string text)
    {
        var a = EditingText;
        if (a == null) return;
        EditingText = null;
        text = text.TrimEnd('\r', '\n');

        if (string.IsNullOrWhiteSpace(text))
        {
            if (!_textIsNew)
            {
                PushUndo(_textSnapshot!);
                Items.Remove(a);
            }
            Select(null);
        }
        else
        {
            var before = _textSnapshot!;
            var o = _textOriginal!;
            bool changed = _textIsNew || text != o.Text || a.FontSize != o.FontSize || a.Color != o.Color;
            a.Text = text;
            UpdateTextBounds(a);
            if (_textIsNew) Items.Add(a);
            if (changed) PushUndo(before);
            Selected = null;
            Select(a);
        }
        _textSnapshot = null;
        InvalidateVisual();
    }

    // ───────────────────────────── Rendering ─────────────────────────────

    protected override void OnRender(DrawingContext dc) => RenderTo(dc, true);

    public void RenderTo(DrawingContext dc, bool interactive)
    {
        if (Image == null) return;
        if (interactive && HasTransparency) dc.DrawRectangle(Checker, null, new Rect(0, 0, Image.PixelWidth, Image.PixelHeight));
        DrawBase(dc);
        for (int i = 0; i < Items.Count; i++)
        {
            var a = Items[i];
            if (interactive && ReferenceEquals(a, EditingText)) continue;
            DrawAnnotation(dc, interactive ? Previewed(a) : a, i);
        }
        if (_fx.Count > Items.Count)
            foreach (var stale in _fx.Keys.Where(k => !Items.Contains(k)).ToList()) _fx.Remove(stale);
        if (interactive)
            foreach (var s in _selection)
                if (!ReferenceEquals(s, EditingText)) DrawSelection(dc, s, _selection.Count == 1);
        if (interactive && CropRect is Rect cr) DrawCropOverlay(dc, cr);
    }

    /// <summary>The screenshot plus the spotlight dimming (which only darkens the capture, never the drawings).</summary>
    private void DrawBase(DrawingContext dc)
    {
        var full = new Rect(0, 0, Image!.PixelWidth, Image.PixelHeight);
        dc.DrawImage(Image, full);

        Geometry? holes = null;
        double strength = SpotlightStrength;
        foreach (var s in Items)
        {
            if (s.Kind != ToolKind.Spotlight || s.Bounds.Width < 1 || s.Bounds.Height < 1) continue;
            var c = s.Center;
            var g = new RectangleGeometry(s.Bounds, 6, 6) { Transform = new RotateTransform(s.Angle, c.X, c.Y) };
            holes = holes == null ? g : Geometry.Combine(holes, g, GeometryCombineMode.Union, null);
            if (s.Strength > 0) strength = s.Strength;
        }
        if (holes == null) return;
        var dim = Geometry.Combine(new RectangleGeometry(full), holes, GeometryCombineMode.Exclude, null);
        double alpha = Math.Clamp(0.08 + strength / 40 * 0.82, 0.05, 0.95);
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)(alpha * 255), 0, 0, 0)), null, dim);
    }

    public BitmapSource Export()
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) RenderTo(dc, false);
        var rtb = new RenderTargetBitmap(Image!.PixelWidth, Image.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    /// <summary>Image used for OCR: the capture with blur/pixelate applied (redacted text stays hidden), without drawings.</summary>
    public BitmapSource ExportForOcr()
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawImage(Image!, new Rect(0, 0, Image!.PixelWidth, Image.PixelHeight));
            foreach (var a in Items)
                if (a.Kind is ToolKind.Blur or ToolKind.Pixelate) DrawAnnotation(dc, a, 0);
        }
        var rtb = new RenderTargetBitmap(Image!.PixelWidth, Image.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    /// <param name="below">How many items (Items[0..below)) lie beneath this one; blur/pixelate process them too.</param>
    private void DrawAnnotation(DrawingContext dc, Annotation a, int below)
    {
        // Border: the same shape drawn wider in the border colour underneath.
        if (a.HasOutline && a.OutlineWidth > 0) DrawAnnotationPass(dc, a, below, a.OutlineColor, a.OutlineWidth);
        DrawAnnotationPass(dc, a, below, a.Color, 0);
    }

    /// <param name="extra">0 = the shape itself; &gt; 0 = its border pass, grown by this many px on every side.</param>
    private void DrawAnnotationPass(DrawingContext dc, Annotation a, int below, Color color, double extra)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        var pen = new Pen(brush, a.Stroke + extra * 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        var c = a.Center;

        switch (a.Kind)
        {
            case ToolKind.Line:
                dc.DrawLine(pen, a.P1, a.P2);
                break;

            case ToolKind.Arrow:
            {
                var dir = a.P2 - a.P1;
                if (dir.Length < 0.5) break;
                var basePt = DrawArrowHead(dc, a.P2, dir, a.Stroke, brush, dir.Length, extra);
                dir.Normalize();
                dc.DrawLine(pen, a.P1, basePt + dir * Math.Min(a.Stroke, (basePt - a.P2).Length * 0.4));
                break;
            }

            case ToolKind.CurvedArrow:
            {
                var dir = a.P2 - a.C;
                if (dir.Length < 0.5) dir = a.P2 - a.P1;
                if (dir.Length < 0.5) break;
                var basePt = DrawArrowHead(dc, a.P2, dir, a.Stroke, brush, (a.P2 - a.P1).Length, extra);
                dir.Normalize();
                var end = basePt + dir * Math.Min(a.Stroke, (basePt - a.P2).Length * 0.4);
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(a.P1, false, false);
                    ctx.QuadraticBezierTo(a.C, end, true, true);
                }
                g.Freeze();
                dc.DrawGeometry(null, pen, g);
                break;
            }

            case ToolKind.Rectangle:
                dc.PushTransform(new RotateTransform(a.Angle, c.X, c.Y));
                dc.DrawRectangle(null, pen, a.Bounds);
                dc.Pop();
                break;

            case ToolKind.Ellipse:
                dc.PushTransform(new RotateTransform(a.Angle, c.X, c.Y));
                dc.DrawEllipse(null, pen, c, a.Bounds.Width / 2, a.Bounds.Height / 2);
                dc.Pop();
                break;

            case ToolKind.Pen:
            case ToolKind.Highlighter:
            {
                if (a.Points.Count < 2) break;
                if (a.Kind == ToolKind.Highlighter)
                {
                    var hb = new SolidColorBrush(Color.FromArgb(0x6E, a.Color.R, a.Color.G, a.Color.B));
                    hb.Freeze();
                    pen = new Pen(hb, a.LineWidth) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                    pen.Freeze();
                }
                var b = a.Bounds;
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(Map(a.Points[0], b), false, false);
                    ctx.PolyLineTo(a.Points.Skip(1).Select(p => Map(p, b)).ToList(), true, true);
                }
                g.Freeze();
                dc.PushTransform(new RotateTransform(a.Angle, c.X, c.Y));
                dc.DrawGeometry(null, pen, g);
                dc.Pop();
                break;
            }

            case ToolKind.Step:
            {
                double r = a.Bounds.Width / 2;
                if (extra > 0)
                {
                    dc.DrawEllipse(brush, null, c, r + Math.Max(1.5, r * 0.12) / 2 + extra, r + Math.Max(1.5, r * 0.12) / 2 + extra);
                    break;
                }
                var ring = new Pen(Brushes.White, Math.Max(1.5, r * 0.12));
                ring.Freeze();
                dc.DrawEllipse(brush, ring, c, r, r);
                double lum = (0.299 * a.Color.R + 0.587 * a.Color.G + 0.114 * a.Color.B) / 255;
                var ft = new FormattedText(a.Number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, StepFace, Math.Max(6, a.FontSize * (a.Number >= 10 ? 0.95 : 1.1)),
                    lum > 0.65 ? Brushes.Black : Brushes.White, 1.0);
                dc.DrawText(ft, new Point(c.X - ft.Width / 2, c.Y - ft.Height / 2));
                break;
            }

            case ToolKind.Text:
                dc.PushTransform(new RotateTransform(a.Angle, c.X, c.Y));
                if (extra > 0)
                {
                    // Outline that follows every letter.
                    var geo = MakeText(a).BuildGeometry(new Point(a.Bounds.X + TextPad, a.Bounds.Y + TextPad));
                    var op = new Pen(brush, extra * 2) { LineJoin = PenLineJoin.Round };
                    op.Freeze();
                    dc.DrawGeometry(brush, op, geo);
                }
                else dc.DrawText(MakeText(a), new Point(a.Bounds.X + TextPad, a.Bounds.Y + TextPad));
                dc.Pop();
                break;

            case ToolKind.Blur:
            case ToolKind.Pixelate:
            {
                if (extra > 0 || a.Bounds.Width < 1 || a.Bounds.Height < 1) break;
                var clip = new RectangleGeometry(a.Bounds) { Transform = new RotateTransform(a.Angle, c.X, c.Y) };
                clip.Freeze();
                if (GetEffect(a, clip.Bounds, below) is not { } fx) break;
                dc.PushClip(clip);
                dc.DrawImage(fx.Bmp, fx.Region);
                dc.Pop();
                break;
            }
        }
    }

    /// <summary>
    /// Renders the image plus every annotation beneath <paramref name="a"/> for the area it covers and applies
    /// the blur / mosaic to that composite, so earlier arrows, steps, text… are blurred too. Cached until anything changes.
    /// </summary>
    private (BitmapSource Bmp, Rect Region)? GetEffect(Annotation a, Rect area, int below)
    {
        int strength = (int)Math.Round(Math.Clamp(a.Strength > 0 ? a.Strength : DefaultStrength, 1, 200));
        bool blur = a.Kind == ToolKind.Blur;
        int pad = blur ? strength * 3 : 0; // 3 box passes reach 3 × radius
        int w = Image!.PixelWidth, h = Image.PixelHeight;

        int x1 = (int)Math.Floor(area.Left) - pad, y1 = (int)Math.Floor(area.Top) - pad;
        if (!blur) { x1 = x1 / strength * strength; y1 = y1 / strength * strength; } // mosaic grid fixed to the image
        int x2 = (int)Math.Ceiling(area.Right) + pad, y2 = (int)Math.Ceiling(area.Bottom) + pad;
        x1 = Math.Max(0, x1); y1 = Math.Max(0, y1); x2 = Math.Min(w, x2); y2 = Math.Min(h, y2);
        if (x2 - x1 < 1 || y2 - y1 < 1) return null;
        var region = new Rect(x1, y1, x2 - x1, y2 - y1);

        var hc = new HashCode();
        hc.Add(a.Kind); hc.Add(strength); hc.Add(region); hc.Add(below);
        for (int i = 0; i < below && i < Items.Count; i++) AddSignature(ref hc, Items[i]);
        foreach (var s in Items) if (s.Kind == ToolKind.Spotlight) AddSignature(ref hc, s); // they dim the base
        int key = hc.ToHashCode();
        if (_fx.TryGetValue(a, out var cached) && cached.Key == key) return (cached.Bmp, cached.Region);

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(-x1, -y1));
            DrawBase(dc);
            for (int i = 0; i < below && i < Items.Count; i++)
                if (!ReferenceEquals(Items[i], EditingText)) DrawAnnotation(dc, Items[i], i);
            dc.Pop();
        }
        var rtb = new RenderTargetBitmap(x2 - x1, y2 - y1, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var bmp = blur ? ImageTools.Blur(rtb, strength) : ImageTools.Pixelate(rtb, strength);
        _fx[a] = (key, bmp, region);
        return (bmp, region);
    }

    private static void AddSignature(ref HashCode hc, Annotation a)
    {
        hc.Add(a.Kind); hc.Add(a.Color); hc.Add(a.Stroke); hc.Add(a.P1); hc.Add(a.P2); hc.Add(a.C);
        hc.Add(a.Bounds); hc.Add(a.Angle); hc.Add(a.Text); hc.Add(a.FontSize); hc.Add(a.Number); hc.Add(a.Strength);
        hc.Add(a.OutlineWidth); hc.Add(a.OutlineColor);
        foreach (var p in a.Points) hc.Add(p);
    }

    private static Point Map(Point n, Rect b) => new(b.X + n.X * b.Width, b.Y + n.Y * b.Height);

    /// <summary>Draws a filled arrow head at tip; returns the head's base point.</summary>
    private static Point DrawArrowHead(DrawingContext dc, Point tip, Vector dir, double stroke, Brush brush, double totalLength, double extra = 0)
    {
        dir.Normalize();
        double len = Math.Min(Math.Max(10, stroke * 3.2 + 6), Math.Max(4, totalLength * 0.6));
        double half = Math.Max(len * 0.55, stroke * 0.9);
        var n = new Vector(-dir.Y, dir.X);
        var basePt = tip - dir * len;
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(tip, true, true);
            ctx.LineTo(basePt + n * half, true, true);
            ctx.LineTo(basePt - n * half, true, true);
        }
        g.Freeze();
        var jp = new Pen(brush, 1 + extra * 2) { LineJoin = PenLineJoin.Round };
        dc.DrawGeometry(brush, jp, g);
        return basePt;
    }

    /// <param name="handles">False with several items selected: they are only marked, not resized one by one.</param>
    private void DrawSelection(DrawingContext dc, Annotation a, bool handles)
    {
        double z = Math.Max(_zoom, 0.01);
        double hs = 9 / z;
        var accent = new SolidColorBrush(AccentColor);
        var dash = new Pen(accent, 1.2 / z) { DashStyle = new DashStyle(new[] { 4.0, 3.0 }, 0) };
        var hPen = new Pen(accent, 1.6 / z);
        var thin = new Pen(accent, 1.2 / z);

        if (a.IsLineLike)
        {
            if (!handles)
            {
                var ring = new Pen(Brushes.White, 1.5 / z);
                dc.DrawEllipse(accent, ring, a.P1, hs / 2, hs / 2);
                dc.DrawEllipse(accent, ring, a.P2, hs / 2, hs / 2);
                return;
            }
            if (a.Kind == ToolKind.CurvedArrow)
            {
                dc.DrawEllipse(accent, new Pen(Brushes.White, 1.5 / z), a.CurveMid, hs / 2 + 1 / z, hs / 2 + 1 / z);
            }
            dc.DrawEllipse(Brushes.White, hPen, a.P1, hs / 2 + 1 / z, hs / 2 + 1 / z);
            dc.DrawEllipse(Brushes.White, hPen, a.P2, hs / 2 + 1 / z, hs / 2 + 1 / z);
            return;
        }

        var c = a.Center;
        var b = a.Bounds;
        dc.PushTransform(new RotateTransform(a.Angle, c.X, c.Y));
        dc.DrawRectangle(null, dash, b);
        if (handles && a.CanRotate)
        {
            var top = new Point(c.X, b.Top);
            var rh = new Point(c.X, b.Top - 26 / z);
            dc.DrawLine(thin, top, rh);
            dc.DrawEllipse(Brushes.White, hPen, rh, hs / 2 + 1 / z, hs / 2 + 1 / z);
        }
        if (handles && a.CanResize)
        {
            foreach (var (hx, hy) in ResizeHandles)
            {
                var p = new Point(c.X + hx * b.Width / 2, c.Y + hy * b.Height / 2);
                dc.DrawRectangle(Brushes.White, hPen, new Rect(p.X - hs / 2, p.Y - hs / 2, hs, hs));
            }
        }
        dc.Pop();
    }

    private static readonly (int, int)[] ResizeHandles = { (-1, -1), (0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0) };

    // ───────────────────────────── Hit testing ─────────────────────────────

    private (DragMode Mode, int Hx, int Hy)? HitHandle(Point p)
    {
        var a = Selected;
        if (a == null || _selection.Count > 1) return null;
        double tol = 8 / Math.Max(_zoom, 0.01);

        if (a.IsLineLike)
        {
            if (Geo.Dist(p, a.P2) <= tol) return (DragMode.P2, 0, 0);
            if (Geo.Dist(p, a.P1) <= tol) return (DragMode.P1, 0, 0);
            if (a.Kind == ToolKind.CurvedArrow && Geo.Dist(p, a.CurveMid) <= tol) return (DragMode.Bend, 0, 0);
            return null;
        }

        var c = a.Center;
        var b = a.Bounds;
        if (a.CanRotate)
        {
            var rh = Geo.Rotate(new Point(c.X, b.Top - 26 / Math.Max(_zoom, 0.01)), c, a.Angle);
            if (Geo.Dist(p, rh) <= tol) return (DragMode.Rotate, 0, 0);
        }
        if (a.CanResize)
        {
            foreach (var (hx, hy) in ResizeHandles)
            {
                var hp = Geo.Rotate(new Point(c.X + hx * b.Width / 2, c.Y + hy * b.Height / 2), c, a.Angle);
                if (Geo.Dist(p, hp) <= tol) return (DragMode.Resize, hx, hy);
            }
        }
        return null;
    }

    private bool Hit(Annotation a, Point p)
    {
        double tol = Math.Max(a.LineWidth / 2, 1) + 5 / Math.Max(_zoom, 0.01);
        switch (a.Kind)
        {
            case ToolKind.Line:
            case ToolKind.Arrow:
                return Geo.DistToSegment(p, a.P1, a.P2) <= tol;

            case ToolKind.CurvedArrow:
            {
                var prev = a.P1;
                for (int i = 1; i <= 32; i++)
                {
                    var q = Geo.Quad(a.P1, a.C, a.P2, i / 32.0);
                    if (Geo.DistToSegment(p, prev, q) <= tol) return true;
                    prev = q;
                }
                return false;
            }

            case ToolKind.Pen:
            case ToolKind.Highlighter:
            {
                var lp = Geo.Rotate(p, a.Center, -a.Angle);
                for (int i = 1; i < a.Points.Count; i++)
                    if (Geo.DistToSegment(lp, Map(a.Points[i - 1], a.Bounds), Map(a.Points[i], a.Bounds)) <= tol) return true;
                return false;
            }

            case ToolKind.Rectangle:
            case ToolKind.Spotlight:
            {
                var lp = Geo.Rotate(p, a.Center, -a.Angle);
                var outer = a.Bounds; outer.Inflate(tol, tol);
                var inner = a.Bounds;
                if (inner.Width > tol * 2 && inner.Height > tol * 2) inner.Inflate(-tol, -tol); else return outer.Contains(lp);
                return outer.Contains(lp) && !inner.Contains(lp);
            }

            case ToolKind.Ellipse:
            {
                var lp = Geo.Rotate(p, a.Center, -a.Angle);
                double rx = Math.Max(a.Bounds.Width / 2, 0.5), ry = Math.Max(a.Bounds.Height / 2, 0.5);
                double dx = (lp.X - a.Center.X) / rx, dy = (lp.Y - a.Center.Y) / ry;
                double d = Math.Sqrt(dx * dx + dy * dy);
                return Math.Abs(d - 1) * Math.Min(rx, ry) <= tol || (Math.Min(rx, ry) < tol * 2 && d <= 1);
            }

            default: // Text, Blur, Pixelate: anywhere inside
            {
                var lp = Geo.Rotate(p, a.Center, -a.Angle);
                var r = a.Bounds; r.Inflate(2, 2);
                return r.Contains(lp);
            }
        }
    }

    private Annotation? HitAny(Point p)
    {
        return HitSelected(p) ?? HitTop(p);
    }

    private Annotation? HitSelected(Point p) => _selection.LastOrDefault(a => Hit(a, p));

    /// <summary>With the text / step tools a click on the selected item edits / numbers; a group is always moved.</summary>
    private bool CanDragBody => _selection.Count > 1 || Tool is not (ToolKind.Text or ToolKind.Step);

    private Annotation? HitTop(Point p)
    {
        for (int i = Items.Count - 1; i >= 0; i--)
            if (Hit(Items[i], p)) return Items[i];
        return null;
    }

    // ───────────────────────────── Mouse ─────────────────────────────

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Image == null) return;
        Focus();
        var p = e.GetPosition(this);
        _down = p;
        _changed = false;
        e.Handled = true;

        if (Tool == ToolKind.Crop && CropRect == null) BeginCrop(); // e.g. after an undo
        if (Tool == ToolKind.Crop && CropRect is Rect cr0)
        {
            _cropOrig = cr0;
            if (HitCropHandle(p) is { } ch) { _cropMode = 3; _hx = ch.Hx; _hy = ch.Hy; }
            else _cropMode = CanMoveCrop(cr0, p) ? 2 : 1;
            CaptureMouse();
            return;
        }

        // Ctrl + click (any tool): add to / remove from the selection. On an empty spot the selection is kept.
        if (Tool != ToolKind.Crop && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            if (HitTop(p) is { } toggled) ToggleSelect(toggled);
            return;
        }

        var handle = HitHandle(p);
        if (handle is { } h)
        {
            BeginDrag(h.Mode, h.Hx, h.Hy);
            return;
        }

        // Any tool: dragging the body of the shape that is already selected moves it.
        if (Tool != ToolKind.Select && CanDragBody && HitSelected(p) != null)
        {
            BeginDrag(DragMode.Move, 0, 0);
            return;
        }

        if (Tool == ToolKind.Select)
        {
            var hit = HitAny(p);
            if (hit == null) { Select(null); return; }
            if (e.ClickCount == 2 && hit.Kind == ToolKind.Text) { RequestTextEdit(hit, false); return; }
            if (!_selection.Contains(hit)) Select(hit); // dragging one of several moves them all
            BeginDrag(DragMode.Move, 0, 0);
            return;
        }

        if (Tool == ToolKind.Text)
        {
            var hit = HitAny(p);
            if (hit is { Kind: ToolKind.Text })
            {
                RequestTextEdit(hit, false);
                return;
            }
            var t = new Annotation
            {
                Kind = ToolKind.Text, Color = CurrentColor, FontSize = CurrentFontSize,
                OutlineWidth = CurrentOutline, OutlineColor = CurrentOutlineColor,
                Bounds = new Rect(p.X - TextPad, p.Y - TextPad - CurrentFontSize * 0.65, 10, 10),
            };
            UpdateTextBounds(t);
            RequestTextEdit(t, true);
            return;
        }

        if (Tool == ToolKind.Step)
        {
            var snap = Snapshot();
            int next = Items.Where(i => i.Kind == ToolKind.Step).Select(i => i.Number).DefaultIfEmpty(0).Max() + 1;
            var step = new Annotation { Kind = ToolKind.Step, Color = CurrentColor, FontSize = CurrentFontSize, Number = next, OutlineWidth = CurrentOutline, OutlineColor = CurrentOutlineColor };
            SetStepBounds(step, p);
            Items.Add(step);
            PushUndo(snap);
            Selected = null;
            Select(step);
            // Allow dragging it into place straight away.
            BeginDrag(DragMode.Move, 0, 0);
            _snapshot = null; // the creation is already one undo step
            return;
        }

        // Start drawing a new shape.
        _snapshot = Snapshot();
        var a = new Annotation
        {
            Kind = Tool, Color = CurrentColor, Stroke = CurrentStroke, P1 = p, P2 = p, C = p, Bounds = new Rect(p, p),
            OutlineWidth = CurrentOutline, OutlineColor = CurrentOutlineColor,
            Strength = Tool switch
            {
                ToolKind.Blur => BlurStrength,
                ToolKind.Pixelate => PixelateStrength,
                ToolKind.Spotlight => SpotlightStrength,
                _ => 0,
            },
        };
        if (a.IsFreehand) _penAbs = new List<Point> { p };
        Items.Add(a);
        Selected = a;
        SelectionChanged?.Invoke();
        _drag = DragMode.Create;
        CaptureMouse();
    }

    private void BeginDrag(DragMode mode, int hx, int hy)
    {
        _snapshot = Snapshot();
        _orig = Selected!.Clone();
        _origs = _selection.Select(i => i.Clone()).ToList();
        _drag = mode;
        _hx = hx; _hy = hy;
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_cropMode != 0)
        {
            UpdateCrop(p);
            return;
        }
        if (_drag == DragMode.None || Selected == null)
        {
            UpdateCursor(p);
            return;
        }

        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        var a = Selected;
        var o = _orig;

        switch (_drag)
        {
            case DragMode.Create:
                UpdateCreate(a, p, shift);
                break;

            case DragMode.Move:
            {
                var d = p - _down;
                if (!_changed && d.Length < 1) return;
                for (int i = 0; i < _selection.Count; i++) MoveFrom(_selection[i], _origs![i], d);
                break;
            }

            case DragMode.Resize:
                Resize(a, o!, p, shift);
                break;

            case DragMode.Rotate:
            {
                var c = o!.Center;
                double ang = Math.Atan2(p.Y - c.Y, p.X - c.X) * 180 / Math.PI + 90;
                if (shift) ang = Math.Round(ang / 15) * 15;
                ang = ((ang % 360) + 360) % 360;
                if (Math.Abs(ang - 360) < 0.01) ang = 0;
                a.Angle = ang;
                break;
            }

            case DragMode.P1:
            {
                var np = shift ? Geo.Snap45(a.P2, p) : p;
                var mid = o!.CurveMid;
                a.P1 = np;
                if (a.Kind == ToolKind.CurvedArrow) KeepBend(a, o, mid);
                break;
            }

            case DragMode.P2:
            {
                var np = shift ? Geo.Snap45(a.P1, p) : p;
                var mid = o!.CurveMid;
                a.P2 = np;
                if (a.Kind == ToolKind.CurvedArrow) KeepBend(a, o, mid);
                break;
            }

            case DragMode.Bend:
                a.C = new Point(2 * p.X - 0.5 * (a.P1.X + a.P2.X), 2 * p.Y - 0.5 * (a.P1.Y + a.P2.Y));
                break;
        }

        _changed = true;
        InvalidateVisual();
    }

    /// <summary>Keeps the curve's relative bend when an endpoint moves.</summary>
    private static void KeepBend(Annotation a, Annotation o, Point _)
    {
        var oldChord = o.P2 - o.P1;
        var newChord = a.P2 - a.P1;
        if (oldChord.Length < 1e-6 || newChord.Length < 1e-6) { a.C = a.Center; return; }
        var oldMid = new Point((o.P1.X + o.P2.X) / 2, (o.P1.Y + o.P2.Y) / 2);
        var off = o.C - oldMid;
        double scale = newChord.Length / oldChord.Length;
        double rot = Vector.AngleBetween(oldChord, newChord);
        a.C = a.Center + Geo.Rotate(off * scale, rot);
    }

    private void UpdateCreate(Annotation a, Point p, bool shift)
    {
        switch (a.Kind)
        {
            case ToolKind.Line:
            case ToolKind.Arrow:
                a.P2 = shift ? Geo.Snap45(a.P1, p) : p;
                break;

            case ToolKind.CurvedArrow:
            {
                a.P2 = shift ? Geo.Snap45(a.P1, p) : p;
                var v = a.P2 - a.P1;
                var n = new Vector(v.Y, -v.X) * 0.25; // bend to the left of the direction
                a.C = a.Center + n;
                break;
            }

            case ToolKind.Pen:
            case ToolKind.Highlighter:
                if (_penAbs != null)
                {
                    if (shift)
                    {
                        // Shift: straight stroke (snapped to 45°) from the starting point.
                        _penAbs = new List<Point> { _penAbs[0], Geo.Snap45(_penAbs[0], p) };
                    }
                    else if (Geo.Dist(_penAbs[^1], p) >= 0.8) _penAbs.Add(p);
                    SetPenPoints(a, _penAbs);
                }
                break;

            default:
            {
                var end = p;
                if (shift)
                {
                    double s = Math.Max(Math.Abs(p.X - _down.X), Math.Abs(p.Y - _down.Y));
                    end = new Point(_down.X + Math.Sign(p.X - _down.X) * s, _down.Y + Math.Sign(p.Y - _down.Y) * s);
                }
                // Alt: draw from the center outwards.
                var start = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) ? _down - (end - _down) : _down;
                a.Bounds = new Rect(start, end);
                break;
            }
        }
    }

    private static void SetPenPoints(Annotation a, List<Point> abs)
    {
        double minX = abs.Min(q => q.X), minY = abs.Min(q => q.Y);
        double maxX = abs.Max(q => q.X), maxY = abs.Max(q => q.Y);
        double w = Math.Max(maxX - minX, 1), h = Math.Max(maxY - minY, 1);
        a.Bounds = new Rect(minX, minY, w, h);
        a.Points = abs.Select(q => new Point((q.X - minX) / w, (q.Y - minY) / h)).ToList();
    }

    private void Resize(Annotation a, Annotation o, Point m, bool keepAspect)
    {
        double th = o.Angle;
        var c = o.Center;
        var b = o.Bounds;
        var anchorLocal = new Point(c.X - _hx * b.Width / 2, c.Y - _hy * b.Height / 2);
        var anchor = Geo.Rotate(anchorLocal, c, th);
        var d = Geo.Rotate(m - anchor, -th);

        double w = _hx != 0 ? Math.Max(MinSize, d.X * _hx) : b.Width;
        double h = _hy != 0 ? Math.Max(MinSize, d.Y * _hy) : b.Height;
        if (keepAspect && _hx != 0 && _hy != 0 && b.Width > 0 && b.Height > 0)
        {
            double s = Math.Max(w / b.Width, h / b.Height);
            w = b.Width * s; h = b.Height * s;
        }
        var off = new Vector(_hx != 0 ? _hx * w / 2 : 0, _hy != 0 ? _hy * h / 2 : 0);
        var nc = anchor + Geo.Rotate(off, th);
        a.Bounds = new Rect(nc.X - w / 2, nc.Y - h / 2, w, h);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_cropMode != 0)
        {
            if (CropRect is Rect r && (r.Width < 4 || r.Height < 4)) CropRect = _cropOrig;
            _cropMode = 0;
            ReleaseMouseCapture();
            CropChanged?.Invoke();
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (_drag == DragMode.None) return;
        FinishDrag();
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        _cropMode = 0;
        if (_drag != DragMode.None) FinishDrag();
        base.OnLostMouseCapture(e);
    }

    private void FinishDrag()
    {
        var mode = _drag;
        _drag = DragMode.None;
        var a = Selected;

        if (mode == DragMode.Create && a != null)
        {
            bool tooSmall = a.Kind switch
            {
                ToolKind.Line or ToolKind.Arrow or ToolKind.CurvedArrow => Geo.Dist(a.P1, a.P2) < 4,
                ToolKind.Pen or ToolKind.Highlighter => a.Points.Count < 2,
                _ => a.Bounds.Width < 3 || a.Bounds.Height < 3,
            };
            if (tooSmall)
            {
                Items.Remove(a);
                Selected = null;
                SelectionChanged?.Invoke();
            }
            else
            {
                PushUndo(_snapshot!);
                SelectionChanged?.Invoke();
            }
        }
        else if (_changed && _snapshot != null)
        {
            PushUndo(_snapshot);
        }

        _penAbs = null;
        _snapshot = null;
        _orig = null;
        _origs = null;
        _changed = false;
        InvalidateVisual();
    }

    private void UpdateCursor(Point p)
    {
        if (Tool == ToolKind.Crop && CropRect is Rect cr)
        {
            Cursor = HitCropHandle(p) is { } ch ? ResizeCursor(ch.Hx, ch.Hy, 0) : CanMoveCrop(cr, p) ? Cursors.SizeAll : Cursors.Cross;
            return;
        }
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            Cursor = HitTop(p) != null ? Cursors.Hand : Cursors.Arrow;
            return;
        }
        var h = HitHandle(p);
        if (h is { } hh)
        {
            Cursor = hh.Mode switch
            {
                DragMode.Rotate => Cursors.Hand,
                DragMode.Resize => ResizeCursor(hh.Hx, hh.Hy, Selected!.Angle),
                _ => Cursors.SizeAll,
            };
            return;
        }
        if (Tool != ToolKind.Select && CanDragBody && HitSelected(p) != null)
        {
            Cursor = Cursors.SizeAll;
            return;
        }
        if (Tool == ToolKind.Select)
        {
            Cursor = HitAny(p) != null ? Cursors.SizeAll : Cursors.Arrow;
            return;
        }
        if (Tool == ToolKind.Text)
        {
            Cursor = HitAny(p) is { Kind: ToolKind.Text } ? Cursors.Hand : Cursors.IBeam;
            return;
        }
        Cursor = Cursors.Cross;
    }

    // ───────────────────────────── Crop ─────────────────────────────

    public Rect? CropRect { get; private set; }
    private int _cropMode; // 0 none, 1 new rect, 2 move, 3 resize
    private Rect _cropOrig;

    public void BeginCrop()
    {
        if (Image == null) return;
        Select(null);
        CropRect = new Rect(0, 0, Image.PixelWidth, Image.PixelHeight);
        CropChanged?.Invoke();
        InvalidateVisual();
    }

    public void CancelCrop()
    {
        if (CropRect == null) return;
        CropRect = null;
        _cropMode = 0;
        CropChanged?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Crops the capture; annotations keep their place and stay editable. Undoable.</summary>
    public bool ApplyCrop()
    {
        if (CropRect is not Rect cr || Image == null) return false;
        int x = (int)Math.Round(cr.X), y = (int)Math.Round(cr.Y);
        int w = Math.Min((int)Math.Round(cr.Width), Image.PixelWidth - x), h = Math.Min((int)Math.Round(cr.Height), Image.PixelHeight - y);
        if (w < 2 || h < 2) return false;
        if (x == 0 && y == 0 && w == Image.PixelWidth && h == Image.PixelHeight) { CancelCrop(); return false; }

        PushUndo(Snapshot());
        var d = new Vector(-x, -y);
        foreach (var a in Items)
        {
            a.P1 += d; a.P2 += d; a.C += d;
            a.Bounds = Rect.Offset(a.Bounds, d);
        }
        SetImage(ImageTools.Crop(Image, new Int32Rect(x, y, w, h)));
        CropChanged?.Invoke();
        return true;
    }

    /// <summary>While the crop still covers the whole image there is nowhere to move it: dragging inside draws a new one.</summary>
    private bool CanMoveCrop(Rect cr, Point p) =>
        cr.Contains(p) && (cr.Width < Image!.PixelWidth - 0.5 || cr.Height < Image.PixelHeight - 0.5);

    private const double CropGrip = 12;

    /// <summary>Corner or edge under the pointer; the whole length of an edge can be dragged, also from just outside the image.</summary>
    private (int Hx, int Hy)? HitCropHandle(Point p)
    {
        if (CropRect is not Rect r) return null;
        double tol = CropGrip / Math.Max(_zoom, 0.01);
        if (p.X < r.Left - tol || p.X > r.Right + tol || p.Y < r.Top - tol || p.Y > r.Bottom + tol) return null;
        // Inside a small crop the grips shrink, so there is always room left to move it.
        int Side(double v, double lo, double hi)
        {
            double inner = Math.Min(tol, (hi - lo) / 4);
            return v <= lo + inner ? -1 : v >= hi - inner ? 1 : 0;
        }
        int hx = Side(p.X, r.Left, r.Right), hy = Side(p.Y, r.Top, r.Bottom);
        return hx == 0 && hy == 0 ? null : (hx, hy);
    }

    private void UpdateCrop(Point p)
    {
        double W = Image!.PixelWidth, H = Image.PixelHeight;
        var cp = new Point(Math.Clamp(p.X, 0, W), Math.Clamp(p.Y, 0, H));
        var o = _cropOrig;
        switch (_cropMode)
        {
            case 1:
            {
                var start = new Point(Math.Clamp(_down.X, 0, W), Math.Clamp(_down.Y, 0, H));
                CropRect = new Rect(start, cp);
                break;
            }
            case 2:
            {
                var d = p - _down;
                CropRect = new Rect(Math.Clamp(o.X + d.X, 0, W - o.Width), Math.Clamp(o.Y + d.Y, 0, H - o.Height), o.Width, o.Height);
                break;
            }
            case 3:
            {
                double l = o.Left, t = o.Top, r = o.Right, b = o.Bottom;
                if (_hx == -1) l = Math.Min(cp.X, r - 8);
                if (_hx == 1) r = Math.Max(cp.X, l + 8);
                if (_hy == -1) t = Math.Min(cp.Y, b - 8);
                if (_hy == 1) b = Math.Max(cp.Y, t + 8);
                CropRect = new Rect(new Point(l, t), new Point(r, b));
                break;
            }
        }
        CropChanged?.Invoke();
        InvalidateVisual();
    }

    private void DrawCropOverlay(DrawingContext dc, Rect cr)
    {
        double z = Math.Max(_zoom, 0.01);
        var full = new Rect(0, 0, Image!.PixelWidth, Image.PixelHeight);
        // Invisible margin, so the borders can also be grabbed from just outside the image.
        dc.DrawRectangle(Brushes.Transparent, null, Rect.Inflate(full, CropGrip / z, CropGrip / z));
        var g = new GeometryGroup { FillRule = FillRule.EvenOdd };
        g.Children.Add(new RectangleGeometry(full));
        g.Children.Add(new RectangleGeometry(cr));
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(0xA0, 0, 0, 0)), null, g);

        var thirds = new Pen(new SolidColorBrush(Color.FromArgb(0x60, 255, 255, 255)), 1 / z);
        for (int i = 1; i <= 2; i++)
        {
            dc.DrawLine(thirds, new Point(cr.X + cr.Width * i / 3, cr.Top), new Point(cr.X + cr.Width * i / 3, cr.Bottom));
            dc.DrawLine(thirds, new Point(cr.Left, cr.Y + cr.Height * i / 3), new Point(cr.Right, cr.Y + cr.Height * i / 3));
        }
        var accent = new SolidColorBrush(AccentColor);
        dc.DrawRectangle(null, new Pen(Brushes.White, 3.5 / z), cr);
        dc.DrawRectangle(null, new Pen(accent, 1.5 / z), cr);

        // Corner brackets + edge bars: accent over a white casing, visible on any image.
        Pen Cap(Brush b, double w) => new(b, w / z) { StartLineCap = PenLineCap.Square, EndLineCap = PenLineCap.Square };
        DrawCropGrips(dc, cr, Cap(Brushes.White, 8), z);
        DrawCropGrips(dc, cr, Cap(accent, 5), z);
    }

    private static void DrawCropGrips(DrawingContext dc, Rect cr, Pen bracket, double z)
    {
        double L = Math.Min(18 / z, Math.Min(cr.Width, cr.Height) / 3);
        foreach (var (hx, hy) in ResizeHandles)
        {
            var hp = new Point(cr.X + (hx + 1) * cr.Width / 2, cr.Y + (hy + 1) * cr.Height / 2);
            if (hx != 0 && hy != 0)
            {
                dc.DrawLine(bracket, hp, new Point(hp.X - hx * L, hp.Y));
                dc.DrawLine(bracket, hp, new Point(hp.X, hp.Y - hy * L));
            }
            else if (hx == 0) dc.DrawLine(bracket, new Point(hp.X - L / 2, hp.Y), new Point(hp.X + L / 2, hp.Y));
            else dc.DrawLine(bracket, new Point(hp.X, hp.Y - L / 2), new Point(hp.X, hp.Y + L / 2));
        }
    }

    private static Cursor ResizeCursor(int hx, int hy, double angle)
    {
        double a = Math.Atan2(hy, hx) * 180 / Math.PI + angle;
        a = ((a % 180) + 180) % 180;
        if (a < 22.5 || a >= 157.5) return Cursors.SizeWE;
        if (a < 67.5) return Cursors.SizeNWSE;
        if (a < 112.5) return Cursors.SizeNS;
        return Cursors.SizeNESW;
    }
}
