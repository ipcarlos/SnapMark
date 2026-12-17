using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using SnapMark.Core;
using SnapMark.Editor;
using SnapMark.Overlay;
using SnapMark.UI;
using Forms = System.Windows.Forms;

namespace SnapMark;

public partial class App : Application
{
    private const string MutexName = "SnapMark.SingleInstance.v1";
    private const string ActivateEventName = "SnapMark.Activate.v1";

    private Mutex? _mutex;
    private EventWaitHandle? _activateEvent;
    private Forms.NotifyIcon? _tray;
    private CountdownWindow? _countdown;
    private CaptureOverlay? _overlay;
    private SettingsWindow? _settingsWindow;
    private HistoryWindow? _historyWindow;
    /// <summary>The editor opened empty from "Open SnapMark"; the next image loads into it while it is still empty.</summary>
    private EditorWindow? _homeEditor;
    private TextBeautifyWindow? _textWindow;

    public static AppSettings Settings { get; private set; } = new();
    public static KeyboardHook? Hook { get; private set; }
    public static new App Current => (App)Application.Current;

    /// <summary>"1.4.0" — from the assembly version (build.ps1 passes -p:Version).</summary>
    public static string Version { get; } = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "1.4.0";

    /// <summary>Window title base: "SnapMark · v1.4.0".</summary>
    public static string AppTitle => $"SnapMark · v{Version}";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

#if DEBUG
        // Developer self-test: SnapMark --bg-test <image> <outDir>
        if (e.Args.Length == 3 && e.Args[0] == "--bg-test")
        {
            RunBackgroundSelfTest(e.Args[1], e.Args[2]);
            return;
        }
#endif
        _mutex = new Mutex(true, MutexName, out bool isFirst);
        if (!isFirst)
        {
            // Already running: ask the running instance to show itself.
            try { EventWaitHandle.OpenExisting(ActivateEventName).Set(); } catch { }
            Shutdown();
            return;
        }

        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        var listener = new Thread(() =>
        {
            while (_activateEvent.WaitOne())
                Dispatcher.BeginInvoke(ShowHome);
        }) { IsBackground = true };
        listener.Start();

        Settings = AppSettings.Load();

        Hook = new KeyboardHook(Settings.Hotkey);
        Hook.Triggered += () => StartCapture(false);
        Hook.RepeatHotkey = Settings.RepeatHotkey;
        Hook.RepeatTriggered += RepeatLastRegion;

        CreateTray();
        StartUpdateChecks();

        bool silent = e.Args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
        if (!Hook.IsInstalled)
            _tray!.ShowBalloonTip(5000, "SnapMark", Tr.ShortcutError, Forms.ToolTipIcon.Warning);
        else if (!silent)
            ShowHome();
    }

    private void CreateTray()
    {
        System.Drawing.Icon icon;
        var res = GetResourceStream(new Uri("pack://application:,,,/Assets/snapmark.ico"));
        using (var s = res!.Stream) icon = new System.Drawing.Icon(s, Forms.SystemInformation.SmallIconSize);

        // Right click opens our own menu (UI/TrayMenu) instead of the system one.
        _tray = new Forms.NotifyIcon { Icon = icon, Visible = true };
        _tray.MouseClick += (_, ev) => { if (ev.Button == Forms.MouseButtons.Left) StartCapture(true); };
        _tray.MouseUp += (_, ev) => { if (ev.Button == Forms.MouseButtons.Right) TrayMenu.ShowAtCursor(); };
        UpdateTrayText();
    }

    public void UpdateTrayText()
    {
        if (_tray == null) return;
        var tip = Available == null ? $"SnapMark — {Settings.Hotkey}" : $"SnapMark · {Tr.UpdateAvailable} {Available.Version}";
        _tray.Text = tip.Length > 63 ? tip[..63] : tip;
    }

    /// <param name="hide">A window to keep out of the screenshot (the empty editor); it comes back when the overlay closes.</param>
    public async void StartCapture(bool fromTray, Window? hide = null)
    {
        if (_overlay != null) return;
        try
        {
            if (hide != null) hide.Hide();
            // Let the tray menu / balloon / hidden window disappear before grabbing the screen.
            if (fromTray || hide != null) await Task.Delay(220);
            if (_overlay != null) { hide?.Show(); return; }

            var windows = WindowFinder.VisibleWindows();
            var (shot, bounds) = ImageTools.CaptureVirtualScreen();
            _overlay = new CaptureOverlay(shot, bounds, windows);
            _overlay.Captured += OnCaptured;
            _overlay.CopyRequested = CopyCapture;
            _overlay.Closed += (_, _) =>
            {
                _overlay = null;
                // Cancelled (or Quick card mode): bring the hidden window back.
                if (hide != null && !hide.IsVisible) { hide.Show(); hide.Activate(); }
                GC.Collect();
            };
            _overlay.Show();
        }
        catch (Exception ex)
        {
            _overlay = null;
            hide?.Show();
            MessageBox.Show((Tr.Spanish ? "No se pudo capturar la pantalla:\n" : "Capture failed:\n") + ex.Message, "SnapMark", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>"Copy" in the capture overlay: clipboard and history only.</summary>
    private static bool CopyCapture(BitmapSource image, Int32Rect screenRect)
    {
        if (!Output.CopyImage(image)) return false;
        Settings.LastRegion = new[] { screenRect.X, screenRect.Y, screenRect.Width, screenRect.Height };
        Settings.Save();
        HistoryStore.Create(image, screenRect);
        return true;
    }

    private void OnCaptured(System.Windows.Media.Imaging.BitmapSource image, Int32Rect screenRect)
    {
        Settings.LastRegion = new[] { screenRect.X, screenRect.Y, screenRect.Width, screenRect.Height };
        Settings.Save();
        var entry = HistoryStore.Create(image, screenRect);
        if (Settings.AfterCapture == "QuickCard")
            new QuickCard(image, screenRect, entry, Output.CopyImage(image)).Show();
        else
            OpenEditor(image, screenRect, entry, null, maximize: true);
    }

    /// <summary>Captures exactly the same rectangle as last time, without the selection overlay.</summary>
    public void RepeatLastRegion()
    {
        if (_overlay != null) return;
        if (Settings.LastRegion is not { Length: 4 } lr)
        {
            StartCapture(false);
            return;
        }
        try
        {
            var (shot, vs) = ImageTools.CaptureVirtualScreen();
            int x1 = Math.Max(lr[0], vs.X), y1 = Math.Max(lr[1], vs.Y);
            int x2 = Math.Min(lr[0] + lr[2], vs.X + vs.Width), y2 = Math.Min(lr[1] + lr[3], vs.Y + vs.Height);
            if (x2 - x1 < 2 || y2 - y1 < 2) { StartCapture(false); return; }
            var crop = ImageTools.Crop(shot, new Int32Rect(x1 - vs.X, y1 - vs.Y, x2 - x1, y2 - y1));
            OnCaptured(crop, new Int32Rect(x1, y1, x2 - x1, y2 - y1));
        }
        catch (Exception ex)
        {
            MessageBox.Show((Tr.Spanish ? "No se pudo capturar la pantalla:\n" : "Capture failed:\n") + ex.Message, "SnapMark", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>Counts down (click-through badge) so menus / hover states can be opened, then starts the capture.</summary>
    public void StartDelayedCapture(int seconds)
    {
        if (_countdown != null || _overlay != null) return;
        _countdown = new CountdownWindow(seconds);
        _countdown.Finished += async () =>
        {
            _countdown = null;
            await Task.Delay(150); // let the badge fade from the screen
            StartCapture(false);
        };
        _countdown.Show();
    }

    /// <param name="maximize">Opens the editor maximized, including when reusing the start window.</param>
    public void OpenEditor(System.Windows.Media.Imaging.BitmapSource image, Int32Rect? screenRect, HistoryEntry? entry, List<Annotation>? annotations, bool maximize = false)
    {
        // The empty start window takes the first image instead of opening another window.
        if (_homeEditor is { IsEmpty: true } home)
        {
            home.LoadImage(image, screenRect, entry, annotations);
            if (!home.IsVisible) home.Show();
            if (maximize) home.WindowState = WindowState.Maximized;
            else if (home.WindowState == WindowState.Minimized) home.WindowState = WindowState.Normal;
            home.Activate();
            return;
        }
        var editor = new EditorWindow(image, screenRect, entry, annotations);
        if (maximize) editor.WindowState = WindowState.Maximized;
        editor.Show();
        editor.Activate();
    }

    /// <summary>"Open SnapMark": the editor without an image, with the start actions in the middle.</summary>
    public void ShowHome() => ShowHomeEditor(maximize: false);

    private EditorWindow ShowHomeEditor(bool maximize)
    {
        if (_homeEditor is not { IsEmpty: true })
        {
            var w = new EditorWindow { WindowState = WindowState.Maximized };
            _homeEditor = w;
            w.Closed += (_, _) => { if (_homeEditor == w) _homeEditor = null; };
            w.Show();
        }
        var home = _homeEditor!;
        if (!home.IsVisible) home.Show();
        if (maximize) home.WindowState = WindowState.Maximized;
        else if (home.WindowState == WindowState.Minimized) home.WindowState = WindowState.Normal;
        home.Activate();
        return home;
    }

    public bool OpenImageFile(string path)
    {
        try
        {
            return OpenImportedImage(ImageTools.LoadFile(path));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"{(Tr.Spanish ? "No se pudo abrir" : "Could not open")} \"{System.IO.Path.GetFileName(path)}\":\n{ex.Message}", "SnapMark", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    public bool OpenImageDialog(Window? owner)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Tr.OpenImageLabel,
            Filter = (Tr.Spanish ? "Imágenes|" : "Images|") + string.Join(";", ImageTools.ImageExtensions.Select(e => "*" + e)) + (Tr.Spanish ? "|Todos los archivos|*.*" : "|All files|*.*"),
            Multiselect = true,
        };
        if (dlg.ShowDialog(owner) != true) return false;
        bool any = false;
        foreach (var f in dlg.FileNames) any |= OpenImageFile(f);
        return any;
    }

    public bool OpenFromClipboard()
    {
        var img = ImageTools.FromClipboard();
        if (img != null) return OpenImportedImage(img, fromClipboard: true);
        var text = TextBeautifyWindow.ClipboardText();
        if (!string.IsNullOrEmpty(text))
        {
            var window = new TextBeautifyWindow(text) { WindowState = WindowState.Maximized };
            window.Show();
            window.Activate();
            return true;
        }
        MessageBox.Show(Tr.ClipboardReadError, "SnapMark", MessageBoxButton.OK, MessageBoxImage.Information);
        return false;
    }

    private bool OpenImportedImage(BitmapSource image, bool fromClipboard = false)
    {
        const int limit = 2000;
        int longest = Math.Max(image.PixelWidth, image.PixelHeight);
        if (longest > limit)
        {
            double scale = (double)limit / longest;
            int width = Math.Max(1, (int)Math.Round(image.PixelWidth * scale));
            int height = Math.Max(1, (int)Math.Round(image.PixelHeight * scale));
            var dialog = new ResizePreview(image, width, height);
            if (fromClipboard)
            {
                dialog.Owner = ShowHomeEditor(maximize: true);
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            if (dialog.ShowDialog() != true) return false;
            image = new TransformedBitmap(image, new System.Windows.Media.ScaleTransform(
                (double)width / image.PixelWidth, (double)height / image.PixelHeight));
            image.Freeze();
        }
        OpenEditor(image, null, null, null, maximize: true);
        return true;
    }

    /// <summary>Opens images dropped from Explorer or another app.</summary>
    public bool OpenDropped(IDataObject data)
    {
        if (data.GetData(DataFormats.FileDrop) is string[] files)
        {
            bool any = false;
            foreach (var f in files.Where(ImageTools.IsImageFile)) any |= OpenImageFile(f);
            return any;
        }
        try
        {
            if (data.GetData("PNG") is System.IO.Stream png)
            {
                var frame = System.Windows.Media.Imaging.BitmapDecoder.Create(png, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
                var tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "snapmark-drop.png");
                using (var fs = System.IO.File.Create(tmp))
                {
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    enc.Frames.Add(frame);
                    enc.Save(fs);
                }
                return OpenImageFile(tmp);
            }
            if (data.GetData(DataFormats.Bitmap) is System.Windows.Media.Imaging.BitmapSource bmp)
            {
                var opaque = new System.Windows.Media.Imaging.FormatConvertedBitmap(bmp, System.Windows.Media.PixelFormats.Bgr32, null, 0);
                opaque.Freeze();
                return OpenImportedImage(opaque);
            }
        }
        catch { }
        return false;
    }

    /// <summary>Opens "Beautify text" with the clipboard text (or brings the open window to the front).</summary>
    public void ShowTextBeautify()
    {
        if (_textWindow == null)
        {
            _textWindow = new TextBeautifyWindow();
            _textWindow.Closed += (_, _) => _textWindow = null;
            _textWindow.Show();
        }
        if (_textWindow.WindowState == WindowState.Minimized) _textWindow.WindowState = WindowState.Normal;
        _textWindow.Activate();
    }

    public void ShowHistory()
    {
        if (_historyWindow == null)
        {
            _historyWindow = new HistoryWindow();
            _historyWindow.Closed += (_, _) => _historyWindow = null;
            _historyWindow.Show();
        }
        if (_historyWindow.WindowState == WindowState.Minimized) _historyWindow.WindowState = WindowState.Normal;
        _historyWindow.Activate();
    }

    public void ShowSettings()
    {
        if (_settingsWindow == null)
        {
            _settingsWindow = new SettingsWindow();
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
    }

#if DEBUG
    private async void RunBackgroundSelfTest(string input, string outDir)
    {
        try
        {
            var img = ImageTools.LoadFile(input);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var raw = await BackgroundRemover.ComputeMaskAsync(img, false);
            var t = sw.ElapsedMilliseconds;
            sw.Restart();
            var mask = await BackgroundRemover.ComputeMaskAsync(img, true);
            var tr = sw.ElapsedMilliseconds - t;
            void Save(System.Windows.Media.Imaging.BitmapSource b, string name)
            {
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b));
                using var fs = System.IO.File.Create(System.IO.Path.Combine(outDir, name));
                enc.Save(fs);
            }
            Save(BackgroundRemover.RemoveBackground(img, mask), "removed.png");
            Save(BackgroundRemover.BlurBackground(img, mask, 14), "blurred.png");
            var soft = BackgroundRemover.Edges(mask, img.PixelWidth, 0, 8);
            Save(BackgroundRemover.RemoveBackground(img, soft), "soft-cutout.png");
            if (BackgroundRemover.CanFocus)
            {
                var depth = BackgroundRemover.DepthMap(img);
                Save(BackgroundRemover.BlurBackground(img, soft, 14, depth, 90, null, mask), "smart-depth.png");
            }
            if (BackgroundRemover.CanSelect)
            {
                var selection = BackgroundRemover.SelectObject(img, img.PixelWidth / 2.0, img.PixelHeight / 2.0);
                var kept = BackgroundRemover.Edges(mask, img.PixelWidth, 0, 0, selection);
                Save(BackgroundRemover.BlurBackground(img, kept, 14), "protected.png");
            }
            Save(BackgroundRemover.ReplaceBackground(img, mask, Beautify.MakeBrush(0)), "replaced.png");
            // Diagnostics: raw vs refined mask, and the subject on solid red (shows any leftover background).
            System.Windows.Media.Imaging.BitmapSource Gray(byte[] m) => System.Windows.Media.Imaging.BitmapSource.Create(img.PixelWidth, img.PixelHeight, 96, 96, System.Windows.Media.PixelFormats.Gray8, null, m, img.PixelWidth);
            Save(Gray(raw), "mask-raw.png");
            Save(Gray(mask), "mask-refined.png");
            var red = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(230, 30, 30));
            Save(BackgroundRemover.ReplaceBackground(img, raw, red), "red-raw.png");
            Save(BackgroundRemover.ReplaceBackground(img, mask, red), "red-refined.png");
            System.IO.File.WriteAllText(System.IO.Path.Combine(outDir, "result.txt"), $"ok {img.PixelWidth}x{img.PixelHeight} mask {t} ms, refine ~{tr} ms (second run includes model)");
        }
        catch (Exception ex)
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(outDir, "result.txt"), "error " + ex);
        }
        Shutdown();
    }
#endif

    public void ExitApp()
    {
        Settings.Save();
        if (_tray != null)
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        Hook?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _daily.Stop();
        _stopChecks.Cancel();
        _tray?.Dispose();
        Hook?.Dispose();
        try { _mutex?.ReleaseMutex(); } catch { }
        base.OnExit(e);
    }
}
