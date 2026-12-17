using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace SnapMark.Editor;

public enum ToolKind { Select, Arrow, CurvedArrow, Line, Rectangle, Ellipse, Pen, Highlighter, Text, Step, Blur, Pixelate, Spotlight, Crop }

/// <summary>
/// One drawn element. Coordinates are image pixels.
/// Line-like kinds use P1/P2 (+C control point for the curve); the rest use Bounds + Angle (degrees, around center).
/// Pen points are normalised (0..1) inside Bounds so they scale with resize.
/// </summary>
public sealed class Annotation
{
    public ToolKind Kind { get; init; }
    public Color Color { get; set; }
    public double Stroke { get; set; } = 3;
    public Point P1 { get; set; }
    public Point P2 { get; set; }
    public Point C { get; set; }
    public Rect Bounds { get; set; }
    public double Angle { get; set; }
    public List<Point> Points { get; set; } = new();
    public string Text { get; set; } = "";
    public double FontSize { get; set; } = 13;
    public int Number { get; set; }

    /// <summary>Border (outline) drawn around the shape / text, in px on each side; 0 = none.</summary>
    public double OutlineWidth { get; set; }
    public Color OutlineColor { get; set; } = Colors.White;

    /// <summary>Blur radius / mosaic block size in px (blur and pixelate only).</summary>
    public double Strength { get; set; }

    public bool IsLineLike => Kind is ToolKind.Arrow or ToolKind.CurvedArrow or ToolKind.Line;
    public bool CanResize => Kind is ToolKind.Rectangle or ToolKind.Ellipse or ToolKind.Pen or ToolKind.Highlighter
        or ToolKind.Blur or ToolKind.Pixelate or ToolKind.Spotlight;
    public bool CanRotate => !IsLineLike && Kind != ToolKind.Step;
    public bool HasStroke => Kind is not (ToolKind.Text or ToolKind.Step or ToolKind.Blur or ToolKind.Pixelate or ToolKind.Spotlight);
    public bool HasStrength => Kind is ToolKind.Blur or ToolKind.Pixelate or ToolKind.Spotlight;
    public bool IsFreehand => Kind is ToolKind.Pen or ToolKind.Highlighter;
    /// <summary>Shapes, arrows, pen strokes, steps and text can have a border (not the translucent highlighter or effects).</summary>
    public bool HasOutline => Kind is ToolKind.Arrow or ToolKind.CurvedArrow or ToolKind.Line or ToolKind.Rectangle or ToolKind.Ellipse
        or ToolKind.Pen or ToolKind.Text or ToolKind.Step;

    /// <summary>Actual drawn width: the highlighter is a wide marker.</summary>
    public double LineWidth => Kind == ToolKind.Highlighter ? Stroke * 5 : Stroke;
    public bool HasFontSize => Kind is ToolKind.Text or ToolKind.Step;

    /// <summary>Diameter of a step marker for a given text size.</summary>
    public static double StepDiameter(double fontSize) => Math.Max(18, Math.Round(fontSize * 1.9));
    public bool HasColor => Kind is not (ToolKind.Blur or ToolKind.Pixelate or ToolKind.Spotlight);

    public Point Center => IsLineLike
        ? new Point((P1.X + P2.X) / 2, (P1.Y + P2.Y) / 2)
        : new Point(Bounds.X + Bounds.Width / 2, Bounds.Y + Bounds.Height / 2);

    /// <summary>Point on the curve at t = 0.5 (used as the draggable bend handle).</summary>
    public Point CurveMid => new(0.25 * P1.X + 0.5 * C.X + 0.25 * P2.X, 0.25 * P1.Y + 0.5 * C.Y + 0.25 * P2.Y);

    public Annotation Clone()
    {
        var a = (Annotation)MemberwiseClone();
        a.Points = new List<Point>(Points);
        return a;
    }
}

internal static class Geo
{
    public static Point Rotate(Point p, Point c, double deg)
    {
        if (deg == 0) return p;
        double r = deg * Math.PI / 180, cos = Math.Cos(r), sin = Math.Sin(r);
        double dx = p.X - c.X, dy = p.Y - c.Y;
        return new Point(c.X + dx * cos - dy * sin, c.Y + dx * sin + dy * cos);
    }

    public static Vector Rotate(Vector v, double deg)
    {
        if (deg == 0) return v;
        double r = deg * Math.PI / 180, cos = Math.Cos(r), sin = Math.Sin(r);
        return new Vector(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }

    public static double Dist(Point a, Point b) => (a - b).Length;

    public static double DistToSegment(Point p, Point a, Point b)
    {
        var ab = b - a;
        double len2 = ab.LengthSquared;
        if (len2 < 1e-9) return Dist(p, a);
        double t = Math.Clamp(Vector.Multiply(p - a, ab) / len2, 0, 1);
        return Dist(p, a + ab * t);
    }

    public static Point Quad(Point p0, Point c, Point p1, double t)
    {
        double u = 1 - t;
        return new Point(u * u * p0.X + 2 * u * t * c.X + t * t * p1.X, u * u * p0.Y + 2 * u * t * c.Y + t * t * p1.Y);
    }

    /// <summary>Constrains p to 45° steps around origin.</summary>
    public static Point Snap45(Point origin, Point p)
    {
        var v = p - origin;
        double len = v.Length;
        double ang = Math.Round(Math.Atan2(v.Y, v.X) / (Math.PI / 4)) * (Math.PI / 4);
        return new Point(origin.X + Math.Cos(ang) * len, origin.Y + Math.Sin(ang) * len);
    }
}
