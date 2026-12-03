using System;
using System.IO;
using System.Linq;
using System.Security;
using Microsoft.Win32;

namespace SlidePanel.Windows;

/// <summary>
/// Reads and updates the per-user Windows logon startup entry for SlidePanel.
/// </summary>
internal static class StartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "SlidePanel";
    private const string LegacyAppName = "EdgePanel";

    public static bool IsSupported => LaunchCommand() is not null;

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(AppName) is string value && !string.IsNullOrWhiteSpace(value);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    public static bool TrySetEnabled(bool enabled, out string? error)
    {
        error = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                error = "无法打开 Windows 启动项注册表键。";
                return false;
            }

            if (!enabled)
            {
                key.DeleteValue(AppName, throwOnMissingValue: false);
                key.DeleteValue(LegacyAppName, throwOnMissingValue: false);
                return true;
            }

            if (LaunchCommand() is not { } command)
            {
                error = "无法定位当前程序路径。";
                return false;
            }
            key.DeleteValue(LegacyAppName, throwOnMissingValue: false);
            key.SetValue(AppName, command, RegistryValueKind.String);
            return true;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            error = $"无法更新开机自启动设置（{ex.Message}）。";
            return false;
        }
    }

    private static string? LaunchCommand()
    {
        string? processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath))
            return null;

        if (!string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase))
            return $"\"{processPath}\" --background";

        string? entryAssembly = Environment.GetCommandLineArgs().FirstOrDefault();
        if (string.IsNullOrWhiteSpace(entryAssembly) ||
            !entryAssembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            return null;
        return $"\"{processPath}\" \"{Path.GetFullPath(entryAssembly)}\" --background";
    }
}
