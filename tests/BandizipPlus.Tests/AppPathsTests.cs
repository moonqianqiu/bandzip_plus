using BandizipPlus.Services;

namespace BandizipPlus.Tests;

internal static class AppPathsTests
{
    public static void Test_ResolveBaseDir_UsesExeDirectory()
    {
        var result = AppPaths.ResolveBaseDir(@"D:\Apps\BandizipPlus\BandizipPlus.exe", @"C:\fallback\");
        Assert.Equal(@"D:\Apps\BandizipPlus", result);
    }

    public static void Test_ResolveBaseDir_FallsBackForDotnetHost()
    {
        var result = AppPaths.ResolveBaseDir(@"C:\Program Files\dotnet\dotnet.exe", @"D:\Apps\BandizipPlus\");
        Assert.Equal(@"D:\Apps\BandizipPlus\", result, "dotnet host must not use dotnet install dir");
    }

    public static void Test_ResolveBaseDir_FallsBackWhenProcessPathMissing()
    {
        Assert.Equal(@"D:\Apps\", AppPaths.ResolveBaseDir(null, @"D:\Apps\"));
        Assert.Equal(@"D:\Apps\", AppPaths.ResolveBaseDir(string.Empty, @"D:\Apps\"));
    }
}