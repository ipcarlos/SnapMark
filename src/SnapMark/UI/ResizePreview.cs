using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using SnapMark.Core;

namespace SnapMark.UI;

internal sealed class ResizePreview : Window
{
    internal ResizePreview(BitmapSource image, int width, int height)
    {
        Title = "Resize image";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = (Brush)FindResource("Panel");
        Foreground = (Brush)FindResource("Fg");

        ShowInTaskbar = false;
        FontFamily = (FontFamily)FindResource("UiFont");
        SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);

        var panel = new StackPanel { Width = 424, Margin = new Thickness(24) };
        panel.Children.Add(new TextBlock
        {
            Text = "Resize image to fit the editor", FontSize = 21, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 6)
        });
        panel.Children.Add(new TextBlock
        {
            Text = "To keep the editor responsive, SnapMark will scale the longest side to 2000 px and preserve the aspect ratio.",
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(25, 25, 25)),
            BorderBrush = (Brush)FindResource("Stroke"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Margin = new Thickness(0, 16, 0, 14),
            Child = new Image { Source = image, Height = 176, Stretch = Stretch.Uniform }
        });

        var sizes = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        sizes.Children.Add(Dimensions("Original size", image.PixelWidth, image.PixelHeight));
        sizes.Children.Add(Dimensions("Resized size", width, height));
        panel.Children.Add(sizes);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Style = (Style)FindResource("GhostButton") };
        var confirm = new Button { Content = "Resize and open", IsDefault = true, Margin = new Thickness(8, 0, 0, 0), Style = (Style)FindResource("PrimaryButton") };
        confirm.Click += (_, _) => DialogResult = true;
        actions.Children.Add(cancel);
        actions.Children.Add(confirm);
        panel.Children.Add(actions);
        Content = panel;
    }

    private StackPanel Dimensions(string label, int width, int height)
    {
        var group = new StackPanel();
        group.Children.Add(new TextBlock { Text = label, Foreground = (Brush)FindResource("Muted"), FontSize = 12 });
        group.Children.Add(new TextBlock { Text = $"{width} × {height} px", FontSize = 16, FontWeight = FontWeights.SemiBold });
        return group;
    }
}
