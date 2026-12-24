using System;

namespace GlieseOS.Tests;

/// <summary>The bench's checks: each prints a line, and a failed one is counted.</summary>
internal static class Check
{
    public static int Passed { get; private set; }

    public static int Failed { get; private set; }

    public static void Case(string title)
    {
        Console.WriteLine();
        Console.WriteLine(title);
    }

    public static void That(bool condition, string what)
    {
        if (condition)
        {
            Passed++;
            Console.WriteLine($"  ok    {what}");
            return;
        }

        Failed++;
        Console.WriteLine($"  FAIL  {what}");
    }

    public static void Equal<T>(T expected, T actual, string what)
    {
        That(Equals(expected, actual), Equals(expected, actual) ? what : $"{what}: expected {expected}, got {actual}");
    }

    public static void Null(string? failure, string what)
    {
        That(failure is null, failure is null ? what : $"{what}: {failure}");
    }

    /// <summary>A failure that names what went wrong.</summary>
    public static void Fails(string? failure, string mentions, string what)
    {
        bool right = failure is not null && failure.Contains(mentions);
        That(right, right ? $"{what}: \"{failure}\"" : $"{what}: expected a failure that mentions \"{mentions}\", got \"{failure}\"");
    }
}
