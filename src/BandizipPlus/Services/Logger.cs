using System.Text;

namespace BandizipPlus.Services;

internal enum LogLevel
{
    Debug = 0,
    Info = 1,
    Warn = 2,
    Error = 3,
}

internal static class Logger
{
    private static readonly object Gate = new();
    private static int _maxBytes = 512 * 1024;
    private static LogLevel _minLevel = LogLevel.Info;

    public static LogLevel ParseLevel(string? value)
    {
        return value?.Trim().ToLowerInvariant() switch
        {
            "debug" => LogLevel.Debug,
            "warn" => LogLevel.Warn,
            "error" => LogLevel.Error,
            _ => LogLevel.Info,
        };
    }

    public static void SetMaxSizeKB(int maxKb)
    {
        lock (Gate)
        {
            _maxBytes = maxKb <= 0 ? 0 : Math.Clamp(maxKb, 64, 10240) * 1024;
        }
    }

    public static void SetMinLevel(LogLevel level)
    {
        lock (Gate)
        {
            _minLevel = level;
        }
    }

    public static void Debug(string message) => Write(LogLevel.Debug, message);

    public static void Info(string message) => Write(LogLevel.Info, message);

    public static void Warn(string message) => Write(LogLevel.Warn, message);

    public static void Error(string message) => Write(LogLevel.Error, message);

    private static void Write(LogLevel level, string message)
    {
        try
        {
            lock (Gate)
            {
                if (level < _minLevel)
                {
                    return;
                }

                Directory.CreateDirectory(AppPaths.BaseDir);

                if (_maxBytes > 0 && File.Exists(AppPaths.LogFile))
                {
                    var info = new FileInfo(AppPaths.LogFile);
                    if (info.Length > _maxBytes)
                    {
                        TrimToHalf(AppPaths.LogFile, _maxBytes / 2);
                    }
                }

                File.AppendAllText(
                    AppPaths.LogFile,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{LevelText(level)}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // 日志失败不能影响主流程
        }
    }

    private static string LevelText(LogLevel level)
    {
        return level switch
        {
            LogLevel.Debug => "DEBUG",
            LogLevel.Warn => "WARN",
            LogLevel.Error => "ERROR",
            _ => "INFO",
        };
    }

    /// <summary>超过上限时丢弃旧的一半，只保留最近一半内容，避免整份日志被清空。</summary>
    private static void TrimToHalf(string path, int keepBytes)
    {
        string tail;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            if (stream.Length <= keepBytes)
            {
                return;
            }

            stream.Seek(-keepBytes, SeekOrigin.End);
            var buffer = new byte[keepBytes];
            var read = 0;
            while (read < buffer.Length)
            {
                var n = stream.Read(buffer, read, buffer.Length - read);
                if (n <= 0)
                {
                    break;
                }

                read += n;
            }

            var start = 0;
            for (var i = 0; i < read; i++)
            {
                if (buffer[i] == (byte)'\n')
                {
                    start = i + 1;
                    break;
                }
            }

            tail = start < read ? Encoding.UTF8.GetString(buffer, start, read - start) : string.Empty;
        }

        var marker = $"--- older log lines trimmed ({DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}) ---{Environment.NewLine}";
        File.WriteAllText(path, marker + tail, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}