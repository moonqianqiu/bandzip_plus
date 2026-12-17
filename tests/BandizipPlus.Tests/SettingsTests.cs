using BandizipPlus.Services;

namespace BandizipPlus.Tests;

internal static class SettingsTests
{
    private static void WithCleanSettings(Action action)
    {
        var path = AppPaths.SettingsFile;
        File.Delete(path);
        try
        {
            action();
        }
        finally
        {
            File.Delete(path);
        }
    }

    public static void Test_Load_NormalizesThemeMode()
    {
        WithCleanSettings(() =>
        {
            File.WriteAllText(AppPaths.SettingsFile, "{\"ThemeMode\": \"Bogus\"}");
            var settings = new SettingsStore().Load();
            Assert.Equal(ThemeManager.System, settings.ThemeMode, "invalid theme must fall back to System");
        });

        WithCleanSettings(() =>
        {
            File.WriteAllText(AppPaths.SettingsFile, "{\"ThemeMode\": null}");
            var settings = new SettingsStore().Load();
            Assert.Equal(ThemeManager.System, settings.ThemeMode, "null theme must fall back to System");
        });
    }

    public static void Test_Load_ClampsValues()
    {
        WithCleanSettings(() =>
        {
            File.WriteAllText(
                AppPaths.SettingsFile,
                "{\"CacheMinutes\": 99999, \"LogMaxKB\": 1, \"LogLevel\": \"warn\"}");
            var settings = new SettingsStore().Load();
            Assert.Equal(24 * 60, settings.CacheMinutes);
            Assert.Equal(64, settings.LogMaxKB);
            Assert.Equal("Warn", settings.LogLevel);
        });

        WithCleanSettings(() =>
        {
            File.WriteAllText(AppPaths.SettingsFile, "{\"CacheMinutes\": -3, \"LogMaxKB\": -5, \"LogLevel\": \"nope\"}");
            var settings = new SettingsStore().Load();
            Assert.Equal(0, settings.CacheMinutes);
            Assert.Equal(512, settings.LogMaxKB);
            Assert.Equal("Info", settings.LogLevel);
        });

        WithCleanSettings(() =>
        {
            File.WriteAllText(AppPaths.SettingsFile, "{\"LogMaxKB\": 0}");
            var settings = new SettingsStore().Load();
            Assert.Equal(0, settings.LogMaxKB);
        });
    }

    public static void Test_Load_CorruptJsonReturnsDefaults()
    {
        WithCleanSettings(() =>
        {
            File.WriteAllText(AppPaths.SettingsFile, "{not json");
            var settings = new SettingsStore().Load();
            Assert.Equal(512, settings.LogMaxKB);
            Assert.Equal("Info", settings.LogLevel);
            Assert.Equal(ThemeManager.System, settings.ThemeMode);
        });
    }

    public static void Test_SaveAndLoad_RoundTrip()
    {
        WithCleanSettings(() =>
        {
            var store = new SettingsStore();
            var original = new AppSettings
            {
                CacheMinutes = 15,
                LogMaxKB = 256,
                LogLevel = "Debug",
                ThemeMode = ThemeManager.Dark,
            };
            store.Save(original);
            var loaded = store.Load();
            Assert.Equal(15, loaded.CacheMinutes);
            Assert.Equal(256, loaded.LogMaxKB);
            Assert.Equal("Debug", loaded.LogLevel);
            Assert.Equal(ThemeManager.Dark, loaded.ThemeMode);
        });
    }
}