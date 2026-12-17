using System;
using System.Windows;
using System.Windows.Interop;
using SnapMark.Core;

namespace SnapMark;

public partial class ReleaseNotesWindow : Window
{
    internal ReleaseNotesWindow(AppRelease release)
    {
        InitializeComponent();
        MaxHeight = Math.Min(600, SystemParameters.WorkArea.Height * 0.8);
        VersionTitle.Text = $"SnapMark {release.Version}";
        Notes.Text = release.Description(Tr.Spanish);
        SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
        Loaded += (_, _) => NotesScroll.Focus();
    }
}
