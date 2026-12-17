using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace SnapMark.UI;

/// <summary>Button content for an action in progress: a small spinner followed by a text.</summary>
internal sealed class BusyLabel : StackPanel
{
    internal BusyLabel(string text, Brush foreground)
    {
        Orientation = Orientation.Horizontal;
        var rotation = new RotateTransform(0, 6, 6);
        Children.Add(new Path
        {
            Width = 12, Height = 12, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center,
            Data = Geometry.Parse("M6,1 A5,5 0 1 1 1,6"), Stroke = foreground, StrokeThickness = 1.8,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = rotation
        });
        Children.Add(new TextBlock { Text = text, Foreground = foreground, VerticalAlignment = VerticalAlignment.Center });
        rotation.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(850)) { RepeatBehavior = RepeatBehavior.Forever });
    }
}
