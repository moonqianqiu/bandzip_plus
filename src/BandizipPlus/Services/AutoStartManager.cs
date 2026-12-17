using Microsoft.Win32;

namespace BandizipPlus.Services;

internal static class AutoStartManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "BandizipPlus";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(ValueName) is string value
                   && MatchesCurrentExecutable(value, Environment.ProcessPath);
        }
        catch
        {
            return false;
        }
    }

    internal static string BuildCommand(string exePath) => $"\"{exePath.Trim()}\" --background";

    /// <summary>启动项必须指向当前程序路径，否则视为未正确开启（例如程序目录移动后）。</summary>
    internal static bool MatchesCurrentExecutable(string? value, string? exePath)
    {
        if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(exePath))
        {
            return false;
        }

        return string.Equals(value.Trim(), BuildCommand(exePath), StringComparison.OrdinalIgnoreCase);
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                        ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);

        if (enabled)
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe))
            {
                throw new InvalidOperationException("无法确定当前程序路径。");
            }

            key.SetValue(ValueName, BuildCommand(exe));
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}