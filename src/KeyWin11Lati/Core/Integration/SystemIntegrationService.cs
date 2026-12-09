using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace KeyWin11Lati.Core.Integration;

public enum AppThemePreference
{
    System = 0,
    Dark = 1,
    Light = 2
}

public sealed class AppSettings
{
    public bool AutoShowOnTextFocus { get; set; } = true;
    public bool ShowFloatingTrigger { get; set; } = true;
    public bool IsDocked { get; set; } = true;
    public double KeyboardHeight { get; set; } = 320;
    public double KeyboardOpacity { get; set; } = 0.96;
    public AppThemePreference Theme { get; set; } = AppThemePreference.System;
    public double? FloatingLeft { get; set; }
    public double? FloatingTop { get; set; }
    public double? FloatingWidth { get; set; }
}

public sealed class SystemIntegrationService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "KeyWin11Lati";
    private const string TabletTipKeyPath = @"Software\Microsoft\TabletTip\1.7";

    private static readonly string SettingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "KeyWin11Lati");

    private static readonly string SettingsFilePath = Path.Combine(SettingsDirectory, "settings.json");

    public AppSettings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var json = File.ReadAllText(SettingsFilePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded is not null)
                {
                    loaded.KeyboardHeight = Math.Clamp(loaded.KeyboardHeight, 240, 520);
                    loaded.KeyboardOpacity = Math.Clamp(loaded.KeyboardOpacity, 0.55, 1.0);
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to defaults on corrupted settings.
        }

        return new AppSettings();
    }

    public void SaveSettings(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsFilePath, json);
        }
        catch
        {
            // Ignore write failures in restricted environments.
        }
    }

    public bool IsAutoStartEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(RunValueName) is string val && !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public bool SetAutoStartEnabled(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (key is null)
            {
                return false;
            }

            if (enable)
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath))
                {
                    return false;
                }

                key.SetValue(RunValueName, $"\"{exePath}\" --minimized", RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(RunValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Checks whether Windows 11 built-in Touch Keyboard auto-invoke is currently suppressed.
    /// </summary>
    public bool IsDefaultTouchKeyboardReplaced()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(TabletTipKeyPath, writable: false);
            if (key?.GetValue("EnableDesktopModeAutoInvoke") is int autoInvoke)
            {
                return autoInvoke == 0;
            }
        }
        catch
        {
            // Ignore registry errors.
        }

        return false;
    }

    /// <summary>
    /// Suppresses or restores Windows 11 built-in Touch Keyboard (TabTip.exe) auto-invoke
    /// so KeyWin11 Lati acts as the active touch keyboard without colliding with the OS popup.
    /// </summary>
    public bool SetReplaceDefaultTouchKeyboard(bool replace)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(TabletTipKeyPath);
            if (key is null)
            {
                return false;
            }

            if (replace)
            {
                key.SetValue("EnableDesktopModeAutoInvoke", 0, RegistryValueKind.DWord);
                key.SetValue("TipbandDesiredVisibility", 0, RegistryValueKind.DWord);
            }
            else
            {
                key.SetValue("EnableDesktopModeAutoInvoke", 1, RegistryValueKind.DWord);
                key.SetValue("TipbandDesiredVisibility", 1, RegistryValueKind.DWord);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }
}
