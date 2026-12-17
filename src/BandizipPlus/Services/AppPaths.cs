namespace BandizipPlus.Services;

/// <summary>
/// 绿色版：所有数据文件（secret.bin / settings.json / log.txt）都放在 BandizipPlus.exe 所在目录，
/// 不写 %LOCALAPPDATA%、不写注册表（开机自启除外，仅在用户手动勾选时写 HKCU Run）。
/// </summary>
internal static class AppPaths
{
    public static string BaseDir { get; } = ResolveBaseDir(Environment.ProcessPath, AppContext.BaseDirectory);

    /// <summary>
    /// 正常运行时取 exe 所在目录；若通过 `dotnet BandizipPlus.dll` 启动（ProcessPath 是 dotnet 主机），
    /// 退回程序集所在目录，避免把数据写到 dotnet 安装目录。
    /// </summary>
    internal static string ResolveBaseDir(string? processPath, string appBaseDir)
    {
        if (!string.IsNullOrEmpty(processPath))
        {
            var processName = Path.GetFileNameWithoutExtension(processPath);
            if (!string.Equals(processName, "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                var exeDir = Path.GetDirectoryName(processPath);
                if (!string.IsNullOrEmpty(exeDir))
                {
                    return exeDir;
                }
            }
        }

        return appBaseDir;
    }

    public static string SecretFile => Path.Combine(BaseDir, "secret.bin");
    public static string SettingsFile => Path.Combine(BaseDir, "settings.json");
    public static string LogFile => Path.Combine(BaseDir, "log.txt");
}