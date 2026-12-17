using BandizipPlus.Services;

namespace BandizipPlus.Tests;

internal static class LoggerTests
{
    public static void Test_ParseLevel()
    {
        Assert.Equal(LogLevel.Debug, Logger.ParseLevel("debug"));
        Assert.Equal(LogLevel.Debug, Logger.ParseLevel(" DEBUG "));
        Assert.Equal(LogLevel.Info, Logger.ParseLevel(null));
        Assert.Equal(LogLevel.Info, Logger.ParseLevel("unknown"));
        Assert.Equal(LogLevel.Warn, Logger.ParseLevel("Warn"));
        Assert.Equal(LogLevel.Error, Logger.ParseLevel("error"));
    }

    public static void Test_Trim_KeepsMostRecentLines()
    {
        var path = AppPaths.LogFile;
        File.Delete(path);
        var oldMax = 512;
        try
        {
            Logger.SetMinLevel(LogLevel.Debug);
            Logger.SetMaxSizeKB(64);
            var line = new string('x', 100);
            for (var i = 0; i < 1200; i++)
            {
                Logger.Info($"line-{i:D4}-{line}");
            }

            Logger.Info("final-marker-line");
            var text = File.ReadAllText(path);
            Assert.True(text.Length < 64 * 1024, $"log too big: {text.Length}");
            Assert.True(text.Contains("older log lines trimmed"), "missing trim marker");
            Assert.True(text.Contains("final-marker-line"), "latest line lost");
            Assert.True(text.Contains("line-1199-"), "recent line lost");
            foreach (var logLine in text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries))
            {
                Assert.True(
                    logLine.StartsWith("--- older log lines trimmed", StringComparison.Ordinal)
                    || logLine.StartsWith("20", StringComparison.Ordinal),
                    "unexpected partial line: " + logLine);
            }
        }
        finally
        {
            Logger.SetMaxSizeKB(oldMax);
            Logger.SetMinLevel(LogLevel.Info);
            File.Delete(path);
        }
    }
}