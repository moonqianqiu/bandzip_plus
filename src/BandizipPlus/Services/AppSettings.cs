using System.Globalization;
using System.Text.Json;

namespace BandizipPlus.Services;

internal static class SettingsLimits
{
    public const int MaxCacheMinutes = 24 * 60;
    public const int MinLogMaxKB = 64;
    public const int MaxLogMaxKB = 10240;
    public const int DefaultLogMaxKB = 512;

    public static bool TryParseCacheMinutes(string? text, out int minutes)
    {
        return int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out minutes)
               && minutes >= 0
               && minutes <= MaxCacheMinutes;
    }

    public static bool TryParseLogMaxKB(string? text, out int maxKb)
    {
        return int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out maxKb)
               && (maxKb == 0 || (maxKb >= MinLogMaxKB && maxKb <= MaxLogMaxKB));
    }
}

internal sealed class AppSettings
{
    /// <summary>解锁后多少分钟内免 Hello；0 表示每次都验证。</summary>
    public int CacheMinutes { get; set; }

    /// <summary>应用外观：System（跟随系统）/ Light / Dark。</summary>
    public string ThemeMode { get; set; } = ThemeManager.System;

    /// <summary>日志文件大小上限（KB）；0 表示不自动清理。</summary>
    public int LogMaxKB { get; set; } = SettingsLimits.DefaultLogMaxKB;

    /// <summary>日志级别：Debug / Info / Warn / Error。</summary>
    public string LogLevel { get; set; } = "Info";
}

internal sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                var json = File.ReadAllText(AppPaths.SettingsFile);
                var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (settings != null)
                {
                    settings.CacheMinutes = Math.Clamp(settings.CacheMinutes, 0, SettingsLimits.MaxCacheMinutes);
                    settings.LogMaxKB = NormalizeLogMaxKB(settings.LogMaxKB);
                    settings.LogLevel = Logger.ParseLevel(settings.LogLevel).ToString();
                    settings.ThemeMode = ThemeManager.Normalize(settings.ThemeMode);
                    return settings;
                }
            }
        }
        catch
        {
            // 配置损坏时退回默认值
        }

        return new AppSettings();
    }

    private static int NormalizeLogMaxKB(int value)
    {
        if (value < 0)
        {
            return SettingsLimits.DefaultLogMaxKB;
        }

        if (value == 0)
        {
            return 0;
        }

        return Math.Clamp(value, SettingsLimits.MinLogMaxKB, SettingsLimits.MaxLogMaxKB);
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(AppPaths.BaseDir);
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        var tempPath = AppPaths.SettingsFile + ".tmp";
        try
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, AppPaths.SettingsFile, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(tempPath);
            }
            catch
            {
                // 清理临时文件失败不覆盖原始异常
            }

            throw;
        }
    }
}