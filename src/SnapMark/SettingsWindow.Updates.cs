using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using SnapMark.Core;

namespace SnapMark;

public partial class SettingsWindow
{
    private CancellationTokenSource? _transfer;
    internal bool Transferring => _transfer != null;
    private AppRelease? _offer;
    private string? _verifiedPath;
    private enum UpdateState { Idle, Downloading, Ready, OpenWork, Failed, LaunchFailed }
    private UpdateState _state;

    internal void FocusUpdates() => Dispatcher.InvokeAsync(() => UpdatesPanel.BringIntoView());

    private void Changes_Click(object sender, RoutedEventArgs e)
    {
        if (_offer is not { } release) return;
        var dialog = new ReleaseNotesWindow(release) { Owner = this };
        dialog.ShowDialog();
    }

    private void AutoUpdates_Click(object sender, RoutedEventArgs e)
    {
        App.Settings.AutoCheckUpdates = AutoUpdates.IsChecked == true;
        App.Settings.Save();
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        await App.Current.CheckUpdatesAsync(true);
        if (IsVisible) FocusUpdates();
    }

    internal void RefreshUpdates()
    {
        var app = App.Current;
        if (_offer != app.Available)
        {
            _offer = app.Available;
            _state = UpdateState.Idle;
            _verifiedPath = null;
        }
        var last = App.Settings.LastUpdateCheck;
        CheckButton.IsEnabled = !app.Checking && _transfer == null;
        UpdateStatus.Text = app.Checking ? Tr.Checking : app.CheckFailed ? Tr.CheckError :
            _offer != null ? $"{Tr.UpdateAvailable} · {_offer.Version}" :
            last == null ? Tr.NotChecked : LastCheckText(last.Value);
        UpdateStatus.Text = $"v{App.Version}  ·  {UpdateStatus.Text}";
        Offer.Visibility = _offer == null ? Visibility.Collapsed : Visibility.Visible;
        ChangesLink.Visibility = _offer != null && !string.IsNullOrWhiteSpace(_offer.Description(Tr.Spanish))
            ? Visibility.Visible : Visibility.Collapsed;
        if (_offer == null) return;
        SkipButton.Content = Tr.Skip;
        SkipButton.IsEnabled = !app.Checking && _transfer == null;
        UpdateButton.IsEnabled = !app.Checking;
        UpdateButton.Content = _transfer != null ? Tr.Cancel :
            _verifiedPath != null ? Tr.Install : $"{Tr.Download} · {_offer.Size / 1e6:0.#} MB";
        DownloadProgress.Visibility = _state == UpdateState.Downloading ? Visibility.Visible : Visibility.Collapsed;
        DownloadMessage.Visibility = _state == UpdateState.Idle ? Visibility.Collapsed : Visibility.Visible;
        DownloadMessage.Text = _state switch
        {
            UpdateState.Downloading => $"{Tr.Downloading} {DownloadProgress.Value:0}%",
            UpdateState.Ready => Tr.InstallHint,
            UpdateState.OpenWork => Tr.CloseWork,
            UpdateState.Failed => Tr.DownloadError,
            UpdateState.LaunchFailed => Tr.InstallError,
            _ => ""
        };
    }

    private static string LastCheckText(DateTimeOffset last)
    {
        string status = Tr.Current;
        if (Version.TryParse(App.Settings.LastAvailableVersion, out var pending) && pending > Version.Parse(App.Version))
            status = $"{(App.Settings.SkippedVersion == pending.ToString() ? Tr.Skipped : Tr.UpdateAvailable)} {pending}";
        return $"{status} · {Tr.LastCheck} {last.LocalDateTime:g}";
    }

    private void Skip_Click(object sender, RoutedEventArgs e) => App.Current.SkipUpdate();

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_transfer != null) { _transfer.Cancel(); return; }
        if (_offer is not { } release || App.Current.Checking) return;
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        _transfer = cts;
        bool installing = _verifiedPath != null;
        try
        {
            if (_verifiedPath == null)
            {
                _state = UpdateState.Downloading;
                DownloadProgress.Value = 0;
                RefreshUpdates();
                FocusUpdates();
                var progress = new Progress<long>(done =>
                {
                    if (_transfer != cts) return;
                    DownloadProgress.Value = 100.0 * done / release.Size;
                    DownloadMessage.Text = $"{Tr.Downloading} {DownloadProgress.Value:0}%";
                });
                _verifiedPath = await App.Current.Updates.DownloadAsync(release, progress, cts.Token);
                _state = UpdateState.Ready;
                return;
            }

            // The second click explicitly confirms the restart. Keep the file locked until launch.
            using var verified = await AppUpdates.VerifyAsync(_verifiedPath, release, cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if (App.Current.HasOpenWork) { _state = UpdateState.OpenWork; return; }
            if (release.Version <= Version.Parse(App.Version)) throw new InvalidOperationException();
            var info = new ProcessStartInfo(_verifiedPath) { UseShellExecute = false };
            info.ArgumentList.Add("/SNAPMARKUPDATE");
            info.ArgumentList.Add("/SILENT");
            info.ArgumentList.Add("/NORESTART");
            info.ArgumentList.Add("/NOCLOSEAPPLICATIONS");
            info.ArgumentList.Add(StartupManager.IsEnabled ? "/MERGETASKS=startup" : "/MERGETASKS=!startup");
            using var setup = Process.Start(info) ?? throw new InvalidOperationException();
            App.Current.ExitApp();
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            _state = installing ? UpdateState.Ready : UpdateState.Idle;
        }
        catch (Exception)
        {
            _verifiedPath = null;
            _state = installing ? UpdateState.LaunchFailed : UpdateState.Failed;
        }
        finally
        {
            _transfer = null;
            if (IsVisible) { RefreshUpdates(); FocusUpdates(); }
        }
    }
}
