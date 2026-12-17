using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using SnapMark.Core;

namespace SnapMark;

/// <summary>Grid of recent captures. Click to reopen in the editor (annotations stay editable).</summary>
public sealed class HistoryWindow : Window
{
    private readonly WrapPanel _grid = new() { Margin = new Thickness(16, 4, 16, 16) };
    private readonly TextBlock _empty;

    public HistoryWindow()
    {
        // Room for 4 captures per row (252 px each) plus margins and the scrollbar.
        Width = Math.Min(1100, SystemParameters.WorkArea.Width - 40); Height = Math.Min(760, SystemParameters.WorkArea.Height - 40); MinWidth = 420; MinHeight = 300;
        Background = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
        Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xE8, 0xE8));
        FontFamily = (FontFamily)FindResource("UiFont");
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;

        var header = new DockPanel { Margin = new Thickness(20, 16, 20, 8) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(actions, Dock.Right);
        var open = new Button { Style = (Style)FindResource("GhostButton"), Margin = new Thickness(0, 0, 8, 0) };
        open.Click += (_, _) =>
        {
            Directory.CreateDirectory(HistoryStore.Root);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{HistoryStore.Root}\"") { UseShellExecute = true });
        };
        var clear = new Button { Style = (Style)FindResource("GhostButton") };
        clear.Click += (_, _) =>
        {
            if (MessageBox.Show(this, Tr.ConfirmClearHistory, "SnapMark", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            HistoryStore.Clear();
            Reload();
        };
        actions.Children.Add(open);
        actions.Children.Add(clear);
        header.Children.Add(actions);
        var summary = new TextBlock
        {
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A)), VerticalAlignment = VerticalAlignment.Center,
        };
        header.Children.Add(summary);

        _empty = new TextBlock
        {
            Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x8C, 0x8C)), Margin = new Thickness(20), Visibility = Visibility.Collapsed,
        };

        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        var body = new StackPanel();
        body.Children.Add(_empty);
        body.Children.Add(_grid);
        root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;

        SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
        void UpdateLabels()
        {
            Title = $"{Tr.History} · {App.AppTitle}";
            open.Content = Tr.OpenFolder;
            clear.Content = Tr.ClearAll;
            summary.Text = Tr.Spanish ? $"Últimas {HistoryStore.MaxEntries} capturas · clic para editar" : $"Last {HistoryStore.MaxEntries} captures · click to edit";
            _empty.Text = App.Settings.KeepHistory ? Tr.NoCapturesYet : Tr.HistoryDisabled;
        }
        UpdateLabels();
        Languages.OnChange(this, () => { UpdateLabels(); Reload(); });
        Activated += (_, _) => Reload();
    }

    private void Reload()
    {
        _grid.Children.Clear();
        var entries = HistoryStore.List();
        _empty.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var e in entries) _grid.Children.Add(MakeTile(e));
    }

    private FrameworkElement MakeTile(HistoryEntry entry)
    {
        var img = new Image { Stretch = Stretch.Uniform, Height = 130 };
        try { img.Source = HistoryStore.LoadBitmap(File.Exists(entry.ThumbPath) ? entry.ThumbPath : entry.ImagePath, 240); }
        catch { /* still being written */ }

        var stack = new StackPanel();
        stack.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x18)), CornerRadius = new CornerRadius(4), Child = img, ClipToBounds = true });
        stack.Children.Add(new TextBlock
        {
            Text = entry.Time.ToString("g"), FontSize = 12, Margin = new Thickness(2, 6, 0, 0),
            Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0xA8, 0xA8)),
        });

        var tile = new Border
        {
            Width = 244, Margin = new Thickness(4), Padding = new Thickness(8), CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x15, 255, 255, 255)), BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand, Child = stack,
        };
        tile.MouseEnter += (_, _) => tile.Background = new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33));
        tile.MouseLeave += (_, _) => tile.Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B));
        tile.MouseLeftButtonUp += (_, _) => Open(entry);

        var menu = new ContextMenu();
        var openItem = new MenuItem { Header = Tr.OpenInEditor };
        openItem.Click += (_, _) => Open(entry);
        var del = new MenuItem { Header = Tr.Delete };
        del.Click += (_, _) => { HistoryStore.Delete(entry); Reload(); };
        menu.Items.Add(openItem);
        menu.Items.Add(del);
        tile.ContextMenu = menu;
        return tile;
    }

    private void Open(HistoryEntry entry)
    {
        var loaded = HistoryStore.Load(entry);
        if (loaded is not { } l) { Reload(); return; }
        App.Current.OpenEditor(l.Image, l.ScreenRect, entry, l.Annotations, maximize: true);
    }
}
