using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;

namespace SnapMark.Core;

/// <summary>Snapshot of visible top-level windows (physical screen pixels), topmost first.</summary>
public static class WindowFinder
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x80, WS_EX_TRANSPARENT = 0x20;
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9, DWMWA_CLOAKED = 14;
    private static readonly HashSet<string> SkipClasses = new() { "Progman", "WorkerW", "Windows.UI.Core.CoreWindow" };

    public static List<Int32Rect> VisibleWindows()
    {
        var list = new List<Int32Rect>();
        var cls = new StringBuilder(256);
        Native.EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
            long ex = Native.GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64();
            if ((ex & WS_EX_TRANSPARENT) != 0) return true;
            if (Native.DwmGetWindowAttribute(h, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;

            cls.Clear();
            Native.GetClassName(h, cls, cls.Capacity);
            string c = cls.ToString();
            if (SkipClasses.Contains(c)) return true;
            if ((ex & WS_EX_TOOLWINDOW) != 0 && c != "Shell_TrayWnd" && c != "Shell_SecondaryTrayWnd") return true;

            if (Native.DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out Native.RECT r, 16) != 0)
                Native.GetWindowRect(h, out r);
            int w = r.Right - r.Left, hh = r.Bottom - r.Top;
            if (w >= 24 && hh >= 24) list.Add(new Int32Rect(r.Left, r.Top, w, hh));
            return true;
        }, IntPtr.Zero);
        return list;
    }
}
