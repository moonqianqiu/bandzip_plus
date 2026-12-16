namespace BandizipPlus.Services;

internal static class AppPaths
{
    public static string BaseDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "BandizipPlus");

    public static string SecretFile => Path.Combine(BaseDir, "secret.bin");
    public static string SettingsFile => Path.Combine(BaseDir, "settings.json");
    public static string LogFile => Path.Combine(BaseDir, "log.txt");
}