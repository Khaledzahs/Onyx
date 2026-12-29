using System.IO;

namespace Onyx.WindowsCheck;

internal sealed partial class FakeDesk
{
    /// <summary>The Recycle Bin of the scripted PC: a folder of the story. Null: Windows can keep nothing there.</summary>
    public string? Bin { get; set; }
    /// <summary>What the dialog for a file answers. Null: it takes it.</summary>
    public string? NoDialog { get; set; }

    public string? Recycle(string path, long bytes)
    {
        // The files of a story are real ones. If a gate ever fails, nothing outside the story may move.
        if (!Onyx.Core.Reach.In(path, Onyx.App.Settings.Home) || !path.Contains(@"\Temp\onyx-", StringComparison.Ordinal)) throw new InvalidOperationException("a check must not touch " + path);
        if (Bin is not { } bin) return "Windows would delete it for good instead";
        Directory.CreateDirectory(bin);
        Directory.Move(path, System.IO.Path.Combine(bin, System.IO.Path.GetFileName(path)));
        Do("recycle " + path);
        return null;
    }

    public Task<string?> Give(string path, nint window, CancellationToken token) { if (NoDialog is null) Do("give " + path); return Task.FromResult(NoDialog); }
}
