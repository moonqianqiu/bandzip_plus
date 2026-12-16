using System.Text.Json;

namespace BandizipPlus.Services;

internal sealed class AppSettings
{
    /// <summary>解锁后多少分钟内免 Hello；0 表示每次都验证。</summary>
    public int CacheMinutes { get; set; }

    public bool AutoStart { get; set; }

    /// <summary>应用外观：System（跟随系统）/ Light / Dark。</summary>
    public string ThemeMode { get; set; } = ThemeManager.System;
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
                    settings.CacheMinutes = Math.Clamp(settings.CacheMinutes, 0, 24 * 60);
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

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(AppPaths.BaseDir);
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(AppPaths.SettingsFile, json);
    }
}