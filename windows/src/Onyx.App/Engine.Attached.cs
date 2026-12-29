using System.IO;
using Onyx.Core;

namespace Onyx.App;

/// <summary>The file that the owner dropped on the dashboard. It stays where it is: only its name and its text are kept, and only until it is taken away or Onyx ends.</summary>
internal sealed partial class Engine
{
    /// <summary>More than this is not read for its text.</summary>
    private const long MostBytes = 25_000_000;
    internal sealed record Paper(string Path, string Size, (string Text, bool All)? Text);
    /// <summary>What is loaded now. Null: nothing.</summary>
    public Paper? FileLoaded { get; private set; }

    /// <summary>Loads a file, or takes the one that is there away (null).</summary>
    /// <returns>Why it was not loaded. Null: all is well.</returns>
    public async Task<string?> Load(string? path)
    {
        if (path is null) { FileLoaded = null; Changed?.Invoke(); return null; }
        try
        {
            var (no, paper) = await Task.Run<(string?, Paper?)>(() =>
            {
                if (Directory.Exists(path)) return ("that is a folder, and I take one file", null);
                if (Barred(Disk.Reach(settings), path) is { } why) return (why, null);
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return (null, new Paper(path, Filing.Size(1, file.Length)[("1 file, ".Length)..], file.Length > MostBytes ? null : Core.Attached.Read(path, file)));
            });
            if (no is not null) return no;
            FileLoaded = paper;
            // "Delete it" and "zip it" mean this one now, and what deletes still goes by the owner's words.
            handled = (path, clock.ElapsedMilliseconds);
            Changed?.Invoke();
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Native.Log("load", e); return "Windows does not let me read it"; }
    }

    /// <summary>For the AI, with every request while it is loaded.</summary>
    private string Papers(Job j)
    {
        if (FileLoaded is not { } p) return "";
        // What stands in it is not kept in the memory of what was asked.
        j.Fed |= Core.Attached.Meant(j.Whole, Path.GetFileName(p.Path));
        return Core.Attached.Lines(p.Path, p.Size, p.Text, j.Whole);
    }
}
