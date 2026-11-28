using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Cumba.Core.Tests;

/// <summary>Marks a public static method with no parameters as a test.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TestAttribute : Attribute;

public sealed class ExpectationFailed(string message) : Exception(message);

/// <summary>Checks that end a test with a readable message when they fail.</summary>
public static class Expect
{
    public static void True(bool condition, string? what = null, [CallerArgumentExpression(nameof(condition))] string? expression = null)
    {
        if (!condition)
        {
            throw new ExpectationFailed(what ?? $"expected true: {expression}");
        }
    }

    public static void False(bool condition, [CallerArgumentExpression(nameof(condition))] string? expression = null) =>
        True(!condition, $"expected false: {expression}");

    public static void Equal<T>(T expected, T actual, [CallerArgumentExpression(nameof(actual))] string? expression = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new ExpectationFailed($"{expression}: expected {Show(expected)}, got {Show(actual)}");
        }
    }

    public static void Near(double expected, double actual, double tolerance = 1e-9, [CallerArgumentExpression(nameof(actual))] string? expression = null)
    {
        if (Math.Abs(expected - actual) > tolerance)
        {
            throw new ExpectationFailed($"{expression}: expected {expected}, got {actual}");
        }
    }

    public static void SequenceEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual, [CallerArgumentExpression(nameof(actual))] string? expression = null)
    {
        var e = expected.ToList();
        var a = actual.ToList();
        if (!e.SequenceEqual(a))
        {
            throw new ExpectationFailed($"{expression}: expected [{string.Join(", ", e.Select(Show))}], got [{string.Join(", ", a.Select(Show))}]");
        }
    }

    public static TException Throws<TException>(Action action) where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException e)
        {
            return e;
        }
        throw new ExpectationFailed($"expected {typeof(TException).Name}");
    }

    private static string Show<T>(T value) => value switch
    {
        null => "null",
        string s => $"\"{s}\"",
        _ => value.ToString() ?? "",
    };
}

public static class Program
{
    /// <summary>Runs every [Test]; an argument filters by class or method name. Exit code 1 on failure.</summary>
    public static int Main(string[] args)
    {
        var filter = args.FirstOrDefault();
        var tests = typeof(Program).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.GetCustomAttribute<TestAttribute>() is not null)
            .Where(m => filter is null || m.DeclaringType!.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || m.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.DeclaringType!.Name, StringComparer.Ordinal)
            .ThenBy(m => m.Name, StringComparer.Ordinal)
            .ToList();
        var failures = 0;
        var clock = Stopwatch.StartNew();
        foreach (var test in tests)
        {
            var name = $"{test.DeclaringType!.Name}.{test.Name}";
            try
            {
                test.Invoke(null, null);
            }
            catch (TargetInvocationException e) when (e.InnerException is not null)
            {
                failures++;
                Console.WriteLine($"FAIL {name}: {e.InnerException.Message}");
                if (e.InnerException is not ExpectationFailed)
                {
                    Console.WriteLine(e.InnerException);
                }
            }
        }
        Console.WriteLine($"{tests.Count - failures} passed, {failures} failed, {clock.ElapsedMilliseconds} ms");
        return failures == 0 && tests.Count > 0 ? 0 : 1;
    }
}

/// <summary>Files next to the test runner and a scratch folder that cleans itself up.</summary>
public static class TestData
{
    public static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", name));

    public static string TempFolder()
    {
        var path = Path.Combine(Path.GetTempPath(), "cumba-tests-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(path);
        return path;
    }
}
