using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using SnapMark.Core;
using SnapMark.Editor;
using SnapMark.Overlay;
using Forms = System.Windows.Forms;

namespace SnapMark;

public partial class App
{
    internal AppUpdates Updates { get; } = new(
        new HttpClient { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 1024 * 1024 },
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapMark", "Updates"));
    internal AppRelease? Available { get; private set; }
    internal bool Checking { get; private set; }
    internal bool CheckFailed { get; private set; }
    internal bool HasOpenWork => Windows.Cast<Window>().Any(w =>
        w is EditorWindow { IsEmpty: false } or TextBeautifyWindow or PinWindow or CaptureOverlay or CountdownWindow or QuickCard);
    private readonly DispatcherTimer _daily = new();
    private readonly CancellationTokenSource _stopChecks = new();
    private bool _manual;
    private DateTimeOffset _lastAttempt;

    private void StartUpdateChecks()
    {
        _daily.Tick += (_, _) =>
        {
            _daily.Interval = TimeSpan.FromMinutes(15);
            if (!Settings.AutoCheckUpdates || Checking || _settingsWindow?.Transferring == true) return;
            // Once after starting, then every 6 hours. A failed check is retried sooner.
            var wait = TimeSpan.FromHours(CheckFailed ? 1 : 6);
            if ((DateTimeOffset.UtcNow - _lastAttempt).Duration() >= wait) _ = CheckUpdatesAsync(false);
        };
        _daily.Interval = TimeSpan.FromSeconds(3);
        _daily.Start();
        if (_tray != null) _tray.BalloonTipClicked += (_, _) => { if (Available != null) ShowUpdates(); };
    }

    internal void ShowUpdates()
    {
        ShowSettings();
        _settingsWindow?.FocusUpdates();
    }

    /// <summary>Opens Settings and starts the same download and install as its button.</summary>
    internal async void InstallUpdate()
    {
        // No new check here: it would block the install that is about to start.
        ShowSettings(checkUpdates: false);
        _settingsWindow?.FocusUpdates();
        while (Checking) await Task.Delay(100);
        _settingsWindow?.StartUpdate();
    }

    private void RefreshOffer()
    {
        UpdateTrayText();
        _settingsWindow?.RefreshUpdates();
        foreach (var editor in Windows.OfType<EditorWindow>()) editor.RefreshUpdateOffer();
    }

    /// <summary>Opening Settings looks for updates, unless automatic checks are off or one has just finished.</summary>
    private void CheckUpdatesOnOpen()
    {
        if (!Settings.AutoCheckUpdates) return;
        // GitHub limits anonymous requests, so reopening the window does not ask again right away.
        if (!CheckFailed && DateTimeOffset.UtcNow - _lastAttempt < TimeSpan.FromMinutes(1)) return;
        _ = CheckUpdatesAsync(false);
    }

    internal void SkipUpdate()
    {
        Settings.SkippedVersion = Available?.Version.ToString();
        Settings.Save();
        Available = null;
        RefreshOffer();
    }

    internal async Task CheckUpdatesAsync(bool manual)
    {
        _manual |= manual;
        if (Checking) return;
        Checking = true;
        _lastAttempt = DateTimeOffset.UtcNow;
        CheckFailed = false;
        _settingsWindow?.RefreshUpdates();
        try
        {
            var next = await Updates.CheckAsync(System.Version.Parse(Version), _stopChecks.Token);
            if (_stopChecks.IsCancellationRequested) return;
            Settings.LastUpdateCheck = DateTimeOffset.UtcNow;
            Settings.LastAvailableVersion = next?.Version.ToString();
            if (next == null || next.Version.ToString() != Settings.SkippedVersion || _manual)
                Settings.SkippedVersion = null;
            Settings.Save();
            if (!_manual && (!Settings.AutoCheckUpdates || (next != null && next.Version.ToString() == Settings.SkippedVersion))) return;
            bool changed = Available?.Version != next?.Version;
            Available = next;
            if (!_manual && next != null && changed && _settingsWindow?.IsActive != true)
                _tray?.ShowBalloonTip(7000, $"SnapMark {next.Version}", Tr.UpdateNotice, Forms.ToolTipIcon.Info);
        }
        catch (OperationCanceledException) when (_stopChecks.IsCancellationRequested) { }
        catch (Exception) { CheckFailed = true; }
        finally
        {
            Checking = _manual = false;
            if (!_stopChecks.IsCancellationRequested) RefreshOffer();
        }
    }
}
