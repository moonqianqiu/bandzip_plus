namespace BandizipPlus.Services;

/// <summary>
/// 绿色版：所有数据文件（secret.bin / settings.json / log.txt）都放在 BandizipPlus.exe 所在目录，
/// 不写 %LOCALAPPDATA%、不写注册表（开机自启除外，仅在用户手动勾选时写 HKCU Run）。
/// </summary>
internal static class AppPaths
{
    public static string BaseDir { get; } = ResolveBaseDir();

    private static string ResolveBaseDir()
    {
        var exeDir = Path.GetDirectoryName(Environment.ProcessPath);
        return string.IsNullOrEmpty(exeDir) ? AppContext.BaseDirectory : exeDir;
    }

    public static string SecretFile => Path.Combine(BaseDir, "secret.bin");
    public static string SettingsFile => Path.Combine(BaseDir, "settings.json");
    public static string LogFile => Path.Combine(BaseDir, "log.txt");
}