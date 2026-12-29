namespace Onyx.App;

/// <summary>
/// The microphone and the camera of this PC. Shut unless the installed app itself started (<see cref="Program.Main"/>): a check whose
/// made-up device is missing or fails is stopped here, and is not handed the owner's real one.
/// </summary>
internal static class Hardware
{
    private static volatile bool allowed;
    /// <summary>How often something reached for a real device that it may not have. A check run with any fails.</summary>
    internal static int Blocked;

    /// <summary>What it was the last time, and who asked.</summary>
    internal static string Last = "";

    internal static void Allow() => allowed = true;

    /// <summary>Stands before every line that opens a real device.</summary>
    internal static void Open(string what)
    {
        if (allowed) return;
        Interlocked.Increment(ref Blocked);
        Last = $"{what}, asked for by {string.Join(" < ", new System.Diagnostics.StackTrace(1).GetFrames().Select(f => f.GetMethod() is { } m ? $"{m.DeclaringType?.Name}.{m.Name}" : "?").Take(7))}";
        throw new InvalidOperationException($"The {what} of this PC stays shut: only the installed app may open it.");
    }
}
