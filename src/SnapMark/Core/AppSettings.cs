using System;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace SnapMark.Core;

public sealed class AppSettings
{
    public string Language { get; set; } = "en";
    public bool AutoCheckUpdates { get; set; } = true;
    public DateTimeOffset? LastUpdateCheck { get; set; }
    public string? LastAvailableVersion { get; set; }
    public string? SkippedVersion { get; set; }
    public Hotkey Hotkey { get; set; } = Hotkey.Default;
    public Hotkey RepeatHotkey { get; set; } = Hotkey.DefaultRepeat;

    /// <summary>Last captured rectangle (absolute physical px: x, y, w, h) for "repeat last region".</summary>
    public int[]? LastRegion { get; set; }
    public double FontSize { get; set; } = 13;
    public string Color { get; set; } = "#FFEF4444";
    public double StrokeWidth { get; set; } = 3;
    /// <summary>Border around shapes / text: always starts off; the last width and colour come back when it is switched on.</summary>
    public double OutlineLastWidth { get; set; } = 3;
    public string OutlineColor { get; set; } = "#FFFFFFFF";
    public double BlurStrength { get; set; } = 10;
    public double PixelateStrength { get; set; } = 12;
    public double SpotlightStrength { get; set; } = 24;

    public bool Beautify { get; set; }
    public int BeautyBackground { get; set; }
    public double BeautyPadding { get; set; } = 40;
    public double BeautyRadius { get; set; } = 12;
    public bool BeautyShadow { get; set; } = true;
    public string? LastSaveFolder { get; set; }

    public TextBeautySettings TextBeauty { get; set; } = new();

    /// <summary>"Editor" (open the editor) or "QuickCard" (copy + small floating card).</summary>
    public string AfterCapture { get; set; } = "Editor";
    public bool KeepHistory { get; set; } = true;

    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SnapMark");
    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch { /* corrupted settings: fall back to defaults */ }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* not critical */ }
    }
}

/// <summary>Options of the "Beautify text" window (code / text to image).</summary>
public sealed class TextBeautySettings
{
    public string CodeFont { get; set; } = "JetBrains Mono";
    public double CodeSize { get; set; } = 16;
    public double CodeLineHeight { get; set; } = 1.5;
    public int Indent { get; set; } = 2;          // 0 = keep original
    public bool LineNumbers { get; set; } = true;

    public string TextFont { get; set; } = "Inter";
    public double TextSize { get; set; } = 16;
    public double TextLineHeight { get; set; } = 1.6;
    public string TextAlign { get; set; } = "Left";
    public double TextWidth { get; set; } = 720;

    public bool Dark { get; set; } = true;
    public bool WindowBar { get; set; } = true;
    public int Background { get; set; }           // Beautify preset index
    public bool Transparent { get; set; }         // no background behind the card
    public double Padding { get; set; } = 40;
    public double Radius { get; set; } = 12;
    public bool Shadow { get; set; } = true;
    public int Scale { get; set; } = 2;
}

public static class StartupManager
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SnapMark";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) != null;
        }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(ValueName, $"\"{Environment.ProcessPath}\" --tray");
        else key.DeleteValue(ValueName, false);
    }
}
