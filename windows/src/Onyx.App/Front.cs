using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// The window in front and the program it belongs to. <see cref="Exe"/> is what Safety calls the "bundle".
/// Store apps run inside ApplicationFrameHost.exe, so <see cref="AppPid"/> and <see cref="Exe"/> name the real app inside.
/// </summary>
internal sealed record Front(nint Hwnd, int Pid, int AppPid, string Exe, string Name)
{
    private const string FrameHost = "applicationframehost.exe";
    private static readonly ConcurrentDictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>No window is open where a request could work. The AI reads the name in the place of an app's.</summary>
    public static readonly Front None = new(0, 0, 0, "", "none, no window is open");

    /// <summary>The same window, or one of the two is a dialog of the other. Another window of the same program is another place: one browser holds the owner's page and a job's.</summary>
    public bool Same(Front? o) => o is not null && Pid == o.Pid && (Belongs(Hwnd, o.Hwnd) || Belongs(o.Hwnd, Hwnd));

    /// <summary>It is this window, or a dialog that belongs to it.</summary>
    public static bool Belongs(nint window, nint top) => window == top || OwnedBy(window, top);

    /// <summary>
    /// The window that a menu, an open list or a pop-up without an owner was opened from. Windows tells only which window of the same thread
    /// is active, and these never are. Any window that one can switch to, and one that has an owner, is its own.
    /// </summary>
    public static nint Opener(nint window)
    {
        if (IsShell(window) || Native.GetWindow(window, Native.GW_OWNER) != 0) return window;
        var ex = (long)Native.GetWindowLongPtr(window, Native.GWL_EXSTYLE);
        if (Listing.Counts(Native.ClassName(window), Native.Title(window).Length > 0, false, (ex & Native.WS_EX_TOOLWINDOW) != 0, (ex & Native.WS_EX_APPWINDOW) != 0, false)) return window;
        var info = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        return GetGUIThreadInfo(Native.GetWindowThreadProcessId(window, out _), ref info) && info.hwndActive != 0 ? info.hwndActive : window;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GUITHREADINFO { public int cbSize; public uint flags; public nint hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret; public Native.RECT rcCaret; }
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);

    private bool IsFrameHost => string.Equals(Path.GetFileName(ExePathOf(Pid) ?? ""), FrameHost, StringComparison.OrdinalIgnoreCase);

    /// <summary>The window title. It is app text, so it never goes in the "App:" line.</summary>
    public string Title => Native.Title(Hwnd);

    /// <summary>The front window, or null when it is Onyx's own, a shell surface (taskbar, Start, search) or there is none.</summary>
    public static Front? Current() => Of(Native.GetForegroundWindow());

    /// <summary>Like <see cref="Current"/>, but a shell surface counts. For steps that open one on purpose, such as the notification panel.</summary>
    public static Front? CurrentAny() => Of(Native.GetForegroundWindow(), shell: true);

    /// <summary>
    /// True for the taskbar, the tray and its overflow, task view, Start, search, the action centre and other shell
    /// surfaces, and for invisible or cloaked windows. None of them is an app to control or return to.
    /// </summary>
    public static bool IsShell(nint hwnd)
    {
        if (hwnd == 0) return true;
        try
        {
            var cls = Native.ClassName(hwnd);
            var exe = cls == "Windows.UI.Core.CoreWindow" ? Native.ExePath(Native.Pid(hwnd)) : null;
            return Desktop.IsShell(cls, exe, Native.IsWindowVisible(hwnd), Native.Cloaked(hwnd));
        }
        catch (Exception e) { Native.Log("shell check", e); return false; }
    }

    public static Front? Of(nint hwnd, bool shell = false)
    {
        if (hwnd == 0) return null;
        if (!shell && IsShell(hwnd)) return null;
        var pid = Native.Pid(hwnd);
        if (pid == 0 || pid == Environment.ProcessId) return null;
        var appPid = pid;
        var path = ExePathOf(pid);
        if (string.Equals(Path.GetFileName(path ?? ""), FrameHost, StringComparison.OrdinalIgnoreCase))
        {
            // The real Store app is a child window of another process.
            var inner = 0;
            Native.EnumChildWindows(hwnd, (child, _) =>
            {
                var p = Native.Pid(child);
                if (p != pid && p != 0) { inner = p; return false; }
                return true;
            }, 0);
            if (inner != 0) { appPid = inner; path = ExePathOf(inner) ?? path; }
        }
        var exe = Path.GetFileName(path ?? "");
        return new Front(hwnd, pid, appPid, exe, NameOf(path, hwnd));
    }

    private static string? ExePathOf(int pid) => Native.ExePath(pid);

    /// <summary>The name people use for the app: the program's description ("Notepad"), else its file name.</summary>
    private static string NameOf(string? path, nint hwnd)
    {
        if (string.IsNullOrEmpty(path)) return "App";
        return Names.GetOrAdd(path, p =>
        {
            try
            {
                var d = FileVersionInfo.GetVersionInfo(p).FileDescription?.Trim();
                if (!string.IsNullOrEmpty(d) && d.Length <= 40) return d;
            }
            catch (Exception e) { Native.Log("name", e); }
            return Path.GetFileNameWithoutExtension(p);
        });
    }

    /// <summary>
    /// Windows of the same program above this one that belong to it: owned by it, or a menu, a combo list or a Chromium
    /// popup. Shell windows, the desktop, tooltips and tool windows never count. A Store app's frame host holds every
    /// Store app, so it has none.
    /// </summary>
    public List<nint> Popups(int most = 4)
    {
        var found = new List<nint>();
        if (IsFrameHost) return found;
        var self = Hwnd;
        var pid = Pid;
        Native.EnumWindows((h, _) =>
        {
            // EnumWindows goes from the top of the Z order down, so everything before this window is above it.
            if (h == self) return false;
            try
            {
                if (Native.IsWindowVisible(h) && Native.Pid(h) == pid && !Native.Cloaked(h))
                {
                    var r = Native.Rect(h);
                    if (r.Right - r.Left > 4 && r.Bottom - r.Top > 4)
                    {
                        var style = (long)Native.GetWindowLongPtr(h, Native.GWL_STYLE);
                        var ex = (long)Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE);
                        if (Desktop.IsPopupOf(Native.ClassName(h), OwnedBy(h, self), (style & Native.WS_POPUP) != 0, (ex & Native.WS_EX_TOOLWINDOW) != 0, Exe))
                            found.Add(h);
                    }
                }
            }
            catch (Exception e) { Native.Log("popups", e); }
            return found.Count < most;
        }, 0);
        return found;
    }

    /// <summary>True when the owner chain of <paramref name="h"/> reaches <paramref name="top"/>.</summary>
    private static bool OwnedBy(nint h, nint top)
    {
        if (top == 0) return false;
        var owner = Native.GetWindow(h, Native.GW_OWNER);
        for (int n = 0; n < 8 && owner != 0; n++)
        {
            if (owner == top) return true;
            owner = Native.GetWindow(owner, Native.GW_OWNER);
        }
        return false;
    }
}
