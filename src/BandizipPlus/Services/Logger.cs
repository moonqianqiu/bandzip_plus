namespace BandizipPlus.Services;

internal static class Logger
{
    private static readonly object Gate = new();

    public static void Log(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.BaseDir);

                if (File.Exists(AppPaths.LogFile))
                {
                    var info = new FileInfo(AppPaths.LogFile);
                    if (info.Length > 512 * 1024)
                    {
                        File.Delete(AppPaths.LogFile);
                    }
                }

                File.AppendAllText(
                    AppPaths.LogFile,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // 日志失败不能影响主流程
        }
    }
}