using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Onyx.App;

internal partial interface IDesk
{
    /// <summary>Puts a file or folder into the Recycle Bin, or leaves it. Null, or why it was left.</summary>
    string? Recycle(string path, long bytes);
    /// <summary>
    /// Writes the path into the name box of the "Open" dialog that belongs to this window, and opens it. It waits a while for the dialog and types nowhere else. Null, or why not.
    /// </summary>
    Task<string?> Give(string path, nint window, CancellationToken token);
}

internal sealed partial class RealDesk
{
    public string? Recycle(string path, long bytes)
    {
        if (Disk.NoBin(path, bytes) is { } no) return no;
        var why = Disk.Recycle(path, out _);
        return why ?? (Path.Exists(path) ? "Windows left it where it is" : null);
    }

    public Task<string?> Give(string path, nint window, CancellationToken token) => Task.Run(() => Given(path, window, token), token);

    [DllImport("user32.dll")] private static extern nint GetDlgItem(nint dialog, int id);
    [DllImport("user32.dll")] private static extern int GetDlgCtrlID(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint SendMessageTimeoutW(nint window, uint message, nint wide, StringBuilder text, uint how, uint ms, out nint result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint SendMessageTimeoutW(nint window, uint message, nint wide, string text, uint how, uint ms, out nint result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostMessageW(nint window, uint message, nint wide, nint more);

    private static string Class(nint window) { var name = new StringBuilder(64); Native.GetClassNameW(window, name, 64); return name.ToString(); }

    /// <summary>The name box of a dialog that opens files, by its number, which is the same in every language. One that saves has another number.</summary>
    private static nint NameBox(nint dialog)
    {
        nint box = 0;
        if (Class(dialog) == "#32770" && GetDlgItem(dialog, 1) != 0)
            Native.EnumChildWindows(dialog, (child, _) => { if (GetDlgCtrlID(child) == 1148 && Class(child) == "Edit") box = child; return box == 0; }, 0);
        return box;
    }

    /// <param name="window">The one that the dialog belongs to. Without one nothing is given, as any other dialog of the owner could take it.</param>
    internal static string? Given(string path, nint window, CancellationToken token, int ms = 5000)
    {
        const uint abort = 2, set = 0x000C, read = 0x000D, command = 0x0111;
        var home = window == 0 ? 0 : Native.GetAncestor(window, Native.GA_ROOTOWNER);
        if (home == 0) return "no window is open that could take it";
        nint dialog = 0, box = 0;
        for (var clock = Stopwatch.StartNew(); ; Thread.Sleep(50))
        {
            token.ThrowIfCancellationRequested();
            Native.EnumWindows((h, _) =>
            {
                if (!Native.IsWindowVisible(h) || Native.GetAncestor(h, Native.GA_ROOTOWNER) != home || NameBox(h) is not (not 0 and var b)) return true;
                (dialog, box) = (h, b);
                return false;
            }, 0);
            if (box != 0) break;
            if (clock.ElapsedMilliseconds > ms) return "no dialog that asks for a file is open. Click the button that uploads or attaches first";
        }
        // A new one fills its box itself as it comes up, so what stands there is read back.
        var holds = new StringBuilder(2048);
        for (int n = 0; n < 20 && holds.ToString() != path; n++)
        {
            token.ThrowIfCancellationRequested();
            if (n > 0) Thread.Sleep(50);
            SendMessageTimeoutW(box, set, 0, path, abort, 1000, out nint _);
            Thread.Sleep(50);
            holds.Clear();
            SendMessageTimeoutW(box, read, holds.Capacity, holds, abort, 1000, out nint _);
        }
        if (holds.ToString() != path) return "the dialog did not take the name";
        PostMessageW(dialog, command, 1, GetDlgItem(dialog, 1));
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 5000; Thread.Sleep(50)) if (!Native.IsWindowVisible(dialog)) return null;
        return "the dialog is still open, so look what it says";
    }
}
