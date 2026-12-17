using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using SnapMark.Core;

namespace SnapMark;

public partial class SettingsWindow : Window
{
    private bool _loading = true;
    private bool _recording;
    private bool _recordingRepeat;

    public SettingsWindow()
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height - 16;
        Title = $"{Tr.Settings} · {App.AppTitle}";
        AutoUpdates.IsChecked = App.Settings.AutoCheckUpdates;
        RefreshUpdates();
        Languages.OnChange(this, () =>
        {
            Title = $"{Tr.Settings} · {App.AppTitle}";
            RefreshUpdates();
            HotkeyHint.Visibility = Visibility.Collapsed;
            StopRecording();
        });
        RefreshHotkeys();
        FontBox.Text = App.Settings.FontSize.ToString(CultureInfo.InvariantCulture);
        StartupCheck.IsChecked = StartupManager.IsEnabled;
        HistoryCheck.IsChecked = App.Settings.KeepHistory;
        if (App.Settings.AfterCapture == "QuickCard") AfterCard.IsChecked = true; else AfterEditor.IsChecked = true;
        VersionText.Text = $"v{App.Version}";
        AboutTitle.Text = App.AppTitle;
        if (App.Hook is { IsInstalled: false }) ShowHint(Tr.HookError);
        _loading = false;

        SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
        Closed += (_, _) => { _transfer?.Cancel(); StopRecording(); };
    }

    private void ShowHint(string text)
    {
        HotkeyHint.Text = text;
        HotkeyHint.Visibility = Visibility.Visible;
    }

    private bool IsRepeat(object sender) => ReferenceEquals(sender, RepeatChangeButton) || ReferenceEquals(sender, RepeatResetButton);

    private void RefreshHotkeys()
    {
        HotkeyText.Text = App.Settings.Hotkey.ToString();
        RepeatHotkeyText.Text = App.Settings.RepeatHotkey.ToString();
        var idle = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3A));
        HotkeyBox.BorderBrush = idle;
        RepeatHotkeyBox.BorderBrush = idle;
        ChangeButton.Content = Tr.Change;
        RepeatChangeButton.Content = Tr.Change;
    }

    private void Change_Click(object sender, RoutedEventArgs e)
    {
        if (App.Hook == null) return;
        bool repeat = IsRepeat(sender);
        if (_recording)
        {
            bool same = _recordingRepeat == repeat;
            StopRecording();
            if (same) return;
        }

        _recording = true;
        _recordingRepeat = repeat;
        (repeat ? RepeatHotkeyText : HotkeyText).Text = Tr.PressTheNewShortcut;
        (repeat ? RepeatHotkeyBox : HotkeyBox).BorderBrush = (Brush)FindResource("Accent");
        (repeat ? RepeatChangeButton : ChangeButton).Content = Tr.Cancel;
        ShowHint(Tr.ShortcutExample);
        App.Hook.Recorder = OnRecorded;
    }

    private void OnRecorded(Hotkey hk)
    {
        if (!_recording) return;
        if (hk.Key == 0x1B && hk.Modifiers == HotkeyModifiers.None) { StopRecording(); return; }

        if (hk.IsUnsafe)
        {
            ShowHint(Tr.Spanish ? $"«{hk}» impediría escribir. Añade Ctrl, Alt, Mayús o Win." : $"\"{hk}\" would block normal typing. Add Ctrl, Alt, Shift or Win.");
            App.Hook!.Recorder = OnRecorded; // keep listening
            return;
        }
        var other = _recordingRepeat ? App.Settings.Hotkey : App.Settings.RepeatHotkey;
        if (other.Equals(hk))
        {
            ShowHint(Tr.Spanish ? $"{hk} ya se usa para la otra captura." : $"{hk} is already used by the other shortcut.");
            App.Hook!.Recorder = OnRecorded;
            return;
        }

        if (_recordingRepeat) { App.Settings.RepeatHotkey = hk; App.Hook!.RepeatHotkey = hk; }
        else { App.Settings.Hotkey = hk; App.Hook!.Hotkey = hk; }
        App.Settings.Save();
        App.Current.UpdateTrayText();
        StopRecording();
        ShowHint(Tr.Spanish ? $"Atajo guardado · {hk}" : $"Saved: {hk}.");
    }

    private void StopRecording()
    {
        if (App.Hook != null) App.Hook.Recorder = null;
        _recording = false;
        RefreshHotkeys();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        StopRecording();
        if (IsRepeat(sender))
        {
            App.Settings.RepeatHotkey = Hotkey.DefaultRepeat;
            if (App.Hook != null) App.Hook.RepeatHotkey = App.Settings.RepeatHotkey;
        }
        else
        {
            App.Settings.Hotkey = Hotkey.Default;
            if (App.Hook != null) App.Hook.Hotkey = App.Settings.Hotkey;
        }
        App.Settings.Save();
        App.Current.UpdateTrayText();
        RefreshHotkeys();
        ShowHint(Tr.RestoredTheDefaultShortcut);
    }

    private void ApplyFont()
    {
        if (double.TryParse(FontBox.Text.Replace(',', '.').Replace("px", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
        {
            App.Settings.FontSize = Math.Clamp(Math.Round(v, 1), 4, 500);
            App.Settings.Save();
        }
        FontBox.Text = App.Settings.FontSize.ToString(CultureInfo.InvariantCulture);
    }

    private void FontBox_LostFocus(object sender, KeyboardFocusChangedEventArgs e) => ApplyFont();

    private void FontBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { ApplyFont(); e.Handled = true; }
    }

    private void Startup_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        try { StartupManager.Set(StartupCheck.IsChecked == true); }
        catch (Exception ex) { ShowHint(Tr.CouldNotChangeStartupSetting + ex.Message); }
    }

    private void After_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.AfterCapture = AfterCard.IsChecked == true ? "QuickCard" : "Editor";
        App.Settings.Save();
    }

    private void History_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.KeepHistory = HistoryCheck.IsChecked == true;
        App.Settings.Save();
    }

    private void About_Click(object sender, RoutedEventArgs e)
    {
        AboutPanel.Visibility = AboutPanel.IsVisible ? Visibility.Collapsed : Visibility.Visible;
        Dispatcher.InvokeAsync(() => AboutButton.BringIntoView());
    }

    private void Release_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                $"https://github.com/ipcarlos/SnapMark/releases/tag/v{App.Version}") { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, Tr.BrowserError, App.AppTitle, MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
