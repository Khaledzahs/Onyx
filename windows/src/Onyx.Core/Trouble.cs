namespace Onyx.Core;

/// <summary>What kind of failure ended a request, in a few words without anything that was said. It goes to the log, and to a test recording.</summary>
public static class Trouble
{
    public static string Of(Exception e) => e switch
    {
        BrainError b => "AI, " + Ai(b.Message),
        OperationCanceledException => "took too long",
        _ => e.GetType().Name switch { "Miss" => "could not find it on the screen", "OnyxError" => "a step on the desktop did not work", var other => "inside Onyx (" + other + ")" },
    };

    /// <summary>Asking again in a moment cannot help: the limit is reached, nobody is signed in, or the program is not there.</summary>
    public static bool Lasts(BrainError e) => Ai(e.Message) is "usage limit reached" or "not signed in" or "not installed or did not start";

    /// <summary>It is about the sign-in or the key, so the owner has to be told where to do that.</summary>
    public static bool SignedOut(BrainError e) => Ai(e.Message) is "not signed in";

    private static string Ai(string says)
    {
        bool Has(params string[] any) => any.Any(a => says.Contains(a, StringComparison.OrdinalIgnoreCase));
        return Has("limit", "quota", "credit", "429") ? "usage limit reached"
            : Has("signed in", "sign in", "logged in", "/login", "OAuth", "authenticat", "API key", "401", "403") ? "not signed in"
            : Has("not installed", "could not start", "shim") ? "not installed or did not start"
            : Has("too long") ? "took too long"
            : Has("broke off", "cut off", "stopped") ? "the answer broke off"
            : Has("overloaded", "529", "500", "503") ? "the service is overloaded"
            : Has("reached", "connection", "network", "internet") ? "no connection"
            : "another error";
    }
}
