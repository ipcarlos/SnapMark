using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Threading;

namespace SnapMark.Core;

[Flags]
public enum HotkeyModifiers { None = 0, Ctrl = 1, Alt = 2, Shift = 4, Win = 8 }

public sealed class Hotkey
{
    public const int VK_SNAPSHOT = 0x2C;

    public HotkeyModifiers Modifiers { get; set; } = HotkeyModifiers.Ctrl;
    public int Key { get; set; } = VK_SNAPSHOT;

    public static Hotkey Default => new();
    public static Hotkey DefaultRepeat => new() { Modifiers = HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, Key = VK_SNAPSHOT };

    public bool Equals(Hotkey other) => other.Modifiers == Modifiers && other.Key == Key;

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Ctrl)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add(Tr.Shift);
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        parts.Add(KeyName(Key));
        return string.Join(" + ", parts);
    }

    public static string KeyName(int vk)
    {
        if (vk == VK_SNAPSHOT) return Tr.PrintScreen;
        var key = KeyInterop.KeyFromVirtualKey(vk);
        return key switch
        {
            >= System.Windows.Input.Key.D0 and <= System.Windows.Input.Key.D9 => ((int)(key - System.Windows.Input.Key.D0)).ToString(),
            System.Windows.Input.Key.Prior => Tr.PageUp,
            System.Windows.Input.Key.Next => Tr.PageDown,
            System.Windows.Input.Key.Oem3 => "`",
            System.Windows.Input.Key.OemMinus => "-",
            System.Windows.Input.Key.OemPlus => "=",
            System.Windows.Input.Key.Scroll => Tr.ScrollLock,
            System.Windows.Input.Key.Pause => Tr.Pause,
            System.Windows.Input.Key.Return => Tr.Spanish ? "Intro" : "Enter",
            System.Windows.Input.Key.Back => Tr.Spanish ? "Retroceso" : "Backspace",
            System.Windows.Input.Key.Escape => "Esc",
            System.Windows.Input.Key.Delete => Tr.Spanish ? "Supr" : "Delete",
            System.Windows.Input.Key.Insert => "Ins",
            System.Windows.Input.Key.Home => Tr.Spanish ? "Inicio" : "Home",
            System.Windows.Input.Key.End => Tr.Spanish ? "Fin" : "End",
            System.Windows.Input.Key.Space => Tr.Spanish ? "Espacio" : "Space",
            System.Windows.Input.Key.CapsLock => Tr.Spanish ? "Bloq Mayús" : "Caps Lock",
            System.Windows.Input.Key.NumLock => Tr.Spanish ? "Bloq Num" : "Num Lock",
            System.Windows.Input.Key.Left => "←",
            System.Windows.Input.Key.Right => "→",
            System.Windows.Input.Key.Up => "↑",
            System.Windows.Input.Key.Down => "↓",
            System.Windows.Input.Key.None => Tr.Spanish ? $"Tecla {vk}" : $"Key {vk}",
            _ => key.ToString(),
        };
    }

    public static bool IsModifierKey(int vk) =>
        vk is 0x10 or 0x11 or 0x12 or >= 0xA0 and <= 0xA5 or 0x5B or 0x5C;

    /// <summary>Plain letters/digits/space without modifiers would hijack normal typing.</summary>
    public bool IsUnsafe => Modifiers == HotkeyModifiers.None &&
        (Key is >= 0x30 and <= 0x5A or 0x20 or 0x0D or 0x08 or 0x09);
}

/// <summary>
/// Global low-level keyboard hook. Unlike RegisterHotKey it also works when another
/// application (e.g. Snipping Tool) already owns the key combination, and it swallows it.
/// </summary>
public sealed class KeyboardHook : IDisposable
{
    private readonly Native.LowLevelKeyboardProc _proc;
    private readonly Dispatcher _dispatcher;
    private IntPtr _hook;
    private int _swallowKeyUp = -1;

    public Hotkey Hotkey { get; set; }
    public Hotkey? RepeatHotkey { get; set; }
    public bool Enabled { get; set; } = true;

    /// <summary>When set, the next non-modifier key press is reported here (and swallowed) instead of triggering.</summary>
    public Action<Hotkey>? Recorder { get; set; }

    public event Action? Triggered;
    public event Action? RepeatTriggered;

    public bool IsInstalled => _hook != IntPtr.Zero;

    public KeyboardHook(Hotkey hotkey)
    {
        Hotkey = hotkey;
        _dispatcher = Dispatcher.CurrentDispatcher;
        _proc = HookProc; // keep delegate alive
        _hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _proc, Native.GetModuleHandle(null), 0);
    }

    private static bool Down(int vk) => (Native.GetAsyncKeyState(vk) & 0x8000) != 0;

    private static HotkeyModifiers CurrentModifiers()
    {
        var m = HotkeyModifiers.None;
        if (Down(0x11)) m |= HotkeyModifiers.Ctrl;
        if (Down(0x12)) m |= HotkeyModifiers.Alt;
        if (Down(0x10)) m |= HotkeyModifiers.Shift;
        if (Down(0x5B) || Down(0x5C)) m |= HotkeyModifiers.Win;
        return m;
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var info = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
            int vk = (int)info.vkCode;
            int msg = (int)wParam;
            bool down = msg is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN;
            bool up = msg is Native.WM_KEYUP or Native.WM_SYSKEYUP;

            if (up && vk == _swallowKeyUp)
            {
                _swallowKeyUp = -1;
                return (IntPtr)1;
            }

            if (down && !Hotkey.IsModifierKey(vk))
            {
                var mods = CurrentModifiers();
                var recorder = Recorder;
                if (recorder != null)
                {
                    Recorder = null;
                    var recorded = new Hotkey { Modifiers = mods, Key = vk };
                    _swallowKeyUp = vk;
                    _dispatcher.BeginInvoke(() => recorder(recorded));
                    return (IntPtr)1;
                }

                if (Enabled && vk == Hotkey.Key && mods == Hotkey.Modifiers)
                {
                    _swallowKeyUp = vk;
                    _dispatcher.BeginInvoke(() => Triggered?.Invoke());
                    return (IntPtr)1;
                }
                if (Enabled && RepeatHotkey != null && vk == RepeatHotkey.Key && mods == RepeatHotkey.Modifiers)
                {
                    _swallowKeyUp = vk;
                    _dispatcher.BeginInvoke(() => RepeatTriggered?.Invoke());
                    return (IntPtr)1;
                }
            }
        }
        return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            Native.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }
}
