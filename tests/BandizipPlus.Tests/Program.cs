using System.Text;
using BandizipPlus.Tests;

Console.OutputEncoding = Encoding.UTF8;
Console.WriteLine("Data dir: " + BandizipPlus.Services.AppPaths.BaseDir);
var failures = 0;
var passed = 0;

foreach (var test in TestRegistry.All())
{
    try
    {
        test.Run();
        passed++;
        Console.WriteLine("PASS " + test.Name);
    }
    catch (Exception ex)
    {
        failures++;
        Console.WriteLine("FAIL " + test.Name + ": " + ex.Message);
    }
}

Console.WriteLine($"{passed} passed, {failures} failed");
return failures == 0 ? 0 : 1;