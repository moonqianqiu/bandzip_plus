using System.Collections;

namespace BandizipPlus.Tests;

internal sealed record TestCase(string Name, Action Run);

internal static class TestRegistry
{
    public static IEnumerable<TestCase> All()
    {
        var cases = new List<TestCase>();
        foreach (var type in typeof(TestRegistry).Assembly.GetTypes().OrderBy(t => t.FullName))
        {
            foreach (var method in type.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                         .Where(m => m.GetParameters().Length == 0 && m.ReturnType == typeof(void)))
            {
                if (method.Name.StartsWith("Test_", StringComparison.Ordinal))
                {
                    var m = method;
                    cases.Add(new TestCase(type.Name + "." + m.Name, () =>
                    {
                        try
                        {
                            m.Invoke(null, null);
                        }
                        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException != null)
                        {
                            throw ex.InnerException;
                        }
                    }));
                }
            }
        }

        return cases;
    }
}

internal static class Assert
{
    public static void True(bool condition, string message = "expected true")
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }

    public static void False(bool condition, string message = "expected false")
    {
        if (condition)
        {
            throw new Exception(message);
        }
    }

    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new Exception((message == null ? string.Empty : message + ": ") + $"expected <{expected}>, got <{actual}>");
        }
    }

    public static void NotNull(object? value, string message = "expected non-null")
    {
        if (value is null)
        {
            throw new Exception(message);
        }
    }

    public static TException Throws<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException ex)
        {
            return ex;
        }

        throw new Exception($"expected {typeof(TException).Name}");
    }
}