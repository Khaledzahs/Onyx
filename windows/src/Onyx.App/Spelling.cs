using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Onyx.App;

/// <summary>Windows' own spelling dictionary (spellcheck.h). It tells a real word from one that speech made of a name.</summary>
internal static class Spelling
{
    private static readonly object gate = new();
    private static readonly ConcurrentDictionary<string, bool> seen = new();
    private static readonly Lazy<ISpellChecker?> english = Later("en-US"), arabic = Later("ar-SA");

    /// <summary>The dictionary has the word, or has it as a name: "table", "London". Then speech did not make it up. Without a dictionary every word is one, and then none is ever changed.</summary>
    public static bool Ordinary(string word) => word.Length > 0 && (Has(word.ToLowerInvariant()) || Has(char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant()));

    /// <summary>A word of the language and not only a name: "invoice", "rose", but not "Sarah".</summary>
    public static bool Word(string word) => Has(word.ToLowerInvariant());

    private static bool Has(string word) => seen.GetOrAdd(word, w =>
    {
        if ((w.Any(c => c >= '\u0600') ? arabic : english).Value is not { } checker) return true;
        try
        {
            lock (gate)
            {
                var errors = checker.Check(w);
                try { return errors.Next(out var error) != 0 || Marshal.FinalReleaseComObject(error) != 0; }
                finally { Marshal.FinalReleaseComObject(errors); }
            }
        }
        catch (Exception e) { Native.Log("spelling", e); return true; }
    });

    /// <summary>Made on a thread of the pool: one made on a thread with windows dies with that thread.</summary>
    private static Lazy<ISpellChecker?> Later(string language) => new(() => Task.Run(() => Checker(language)).GetAwaiter().GetResult());

    private static ISpellChecker? Checker(string language)
    {
        try
        {
            var factory = (ISpellCheckerFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(new("7AB36653-1796-484B-BDFA-E74F1DB7C1DC"), true)!)!;
            return factory.IsSupported(language) ? factory.CreateSpellChecker(language) : null;
        }
        catch (Exception e) { Native.Log("spelling", e); return null; }
    }

    [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellCheckerFactory
    {
        nint Languages();
        [return: MarshalAs(UnmanagedType.Bool)] bool IsSupported([MarshalAs(UnmanagedType.LPWStr)] string language);
        ISpellChecker CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string language);
    }

    [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellChecker
    {
        nint Language();
        IEnumSpellingError Check([MarshalAs(UnmanagedType.LPWStr)] string text);
    }

    [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumSpellingError
    {
        /// <summary>1 when there is no further error.</summary>
        [PreserveSig] int Next([MarshalAs(UnmanagedType.Interface)] out object error);
    }
}
