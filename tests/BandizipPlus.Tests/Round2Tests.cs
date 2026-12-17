using BandizipPlus.Services;
using Microsoft.Win32;

namespace BandizipPlus.Tests;

internal static class Round2Tests
{
    public static void Test_SettingsLimits_CacheMinutes()
    {
        Assert.True(SettingsLimits.TryParseCacheMinutes("0", out var v) && v == 0);
        Assert.True(SettingsLimits.TryParseCacheMinutes("1440", out v) && v == 1440);
        Assert.True(SettingsLimits.TryParseCacheMinutes(" 30 ", out v) && v == 30);
        Assert.False(SettingsLimits.TryParseCacheMinutes("-1", out _));
        Assert.False(SettingsLimits.TryParseCacheMinutes("1441", out _));
        Assert.False(SettingsLimits.TryParseCacheMinutes("abc", out _));
        Assert.False(SettingsLimits.TryParseCacheMinutes(null, out _));
    }

    public static void Test_SettingsLimits_LogMaxKB()
    {
        Assert.True(SettingsLimits.TryParseLogMaxKB("0", out var v) && v == 0);
        Assert.True(SettingsLimits.TryParseLogMaxKB("64", out v) && v == 64);
        Assert.True(SettingsLimits.TryParseLogMaxKB("10240", out v) && v == 10240);
        Assert.True(SettingsLimits.TryParseLogMaxKB(" 512 ", out v) && v == 512);
        Assert.False(SettingsLimits.TryParseLogMaxKB("63", out _));
        Assert.False(SettingsLimits.TryParseLogMaxKB("10241", out _));
        Assert.False(SettingsLimits.TryParseLogMaxKB("-1", out _));
        Assert.False(SettingsLimits.TryParseLogMaxKB("abc", out _));
    }

    public static void Test_AutoStart_MatchesCurrentExecutable()
    {
        const string exe = @"D:\Apps\BandizipPlus\BandizipPlus.exe";
        Assert.Equal("\"D:\\Apps\\BandizipPlus\\BandizipPlus.exe\" --background", AutoStartManager.BuildCommand(exe));
        Assert.True(AutoStartManager.MatchesCurrentExecutable("\"D:\\Apps\\BandizipPlus\\BandizipPlus.exe\" --background", exe), "exact match");
        Assert.True(AutoStartManager.MatchesCurrentExecutable("  \"d:\\apps\\bandizipplus\\bandizipplus.exe\" --background  ", exe), "case-insensitive match");
        Assert.False(AutoStartManager.MatchesCurrentExecutable("\"D:\\Old\\BandizipPlus.exe\" --background", exe), "stale path must not count as enabled");
        Assert.False(AutoStartManager.MatchesCurrentExecutable("\"D:\\Apps\\BandizipPlus\\BandizipPlus.exe\"", exe));
        Assert.False(AutoStartManager.MatchesCurrentExecutable("", exe));
        Assert.False(AutoStartManager.MatchesCurrentExecutable(null, exe));
        Assert.False(AutoStartManager.MatchesCurrentExecutable("\"D:\\Apps\\BandizipPlus\\BandizipPlus.exe\" --background", null));
    }

    public static void Test_UnlockCoordinator_ClearsCacheOnLockOrDisconnect()
    {
        Assert.True(UnlockCoordinator.ShouldClearCache(SessionSwitchReason.SessionLock));
        Assert.True(UnlockCoordinator.ShouldClearCache(SessionSwitchReason.SessionLogoff));
        Assert.True(UnlockCoordinator.ShouldClearCache(SessionSwitchReason.ConsoleDisconnect));
        Assert.True(UnlockCoordinator.ShouldClearCache(SessionSwitchReason.RemoteDisconnect));

        Assert.False(UnlockCoordinator.ShouldClearCache(SessionSwitchReason.SessionUnlock));
        Assert.False(UnlockCoordinator.ShouldClearCache(SessionSwitchReason.ConsoleConnect));
        Assert.False(UnlockCoordinator.ShouldClearCache(SessionSwitchReason.RemoteConnect));
        Assert.False(UnlockCoordinator.ShouldClearCache(SessionSwitchReason.SessionLogon));
    }

    public static void Test_Settings_SaveLeavesNoTempFile()
    {
        try
        {
            new SettingsStore().Save(new AppSettings());
            Assert.False(File.Exists(AppPaths.SettingsFile + ".tmp"), "temp file must be moved away");
            Assert.True(File.Exists(AppPaths.SettingsFile));
        }
        finally
        {
            File.Delete(AppPaths.SettingsFile);
        }
    }

    public static void Test_SecretStore_SaveLeavesNoTempFile()
    {
        try
        {
            var store = new SecretStore();
            store.Save(new byte[8]);
            Assert.False(File.Exists(AppPaths.SecretFile + ".tmp"), "temp file must be moved away");
            Assert.True(store.Load() != null);
        }
        finally
        {
            File.Delete(AppPaths.SecretFile);
        }
    }

    public static void Test_MasterPasswordCache_NegativeTtlClears()
    {
        var cache = new MasterPasswordCache();
        cache.Set("secret", TimeSpan.FromMinutes(1));
        cache.Set("secret", TimeSpan.FromSeconds(-1));
        Assert.False(cache.TryGet(out _));
    }

    public static void Test_Settings_LoadPreservesErrorLogLevel()
    {
        try
        {
            File.WriteAllText(AppPaths.SettingsFile, "{\"LogLevel\": \"error\"}");
            var settings = new SettingsStore().Load();
            Assert.Equal("Error", settings.LogLevel);
        }
        finally
        {
            File.Delete(AppPaths.SettingsFile);
        }
    }
}