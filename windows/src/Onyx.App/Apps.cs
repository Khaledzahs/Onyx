using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using Onyx.Core;

namespace Onyx.App;

/// <summary>One thing that open can start.</summary>
/// <param name="Kind">
/// lnk (a Start menu shortcut), url (an internet shortcut such as a Steam game), store (a packaged app by its AUMID),
/// apps (any other shell:AppsFolder entry: desktop apps, installed web apps), exe, or folder.
/// </param>
/// <param name="Exe">The program's file name for Safety, the AUMID for Store apps, null for a folder or when unknown.</param>
internal sealed record AppEntry(string Name, string Kind, string Target, string? Exe);

/// <summary>
/// Finds an installed app or a home folder by spoken name (the Windows twin of Apps in Input.swift).
/// Reads the Start menu shortcuts (.lnk and .url) of all users and this user, and every app in shell:AppsFolder
/// (Store apps, installed web apps, Steam games and desktop apps).
/// </summary>
internal sealed class Apps
{
    private readonly Dictionary<string, AppEntry> index = new();
    public List<string> Names { get; } = new();

    private static readonly Dictionary<string, string> Alias = new()
    {
        ["files"] = "file explorer", ["explorer"] = "file explorer", ["windows explorer"] = "file explorer", ["chrome"] = "google chrome",
        ["code"] = "visual studio code", ["vs code"] = "visual studio code", ["edge"] = "microsoft edge", ["word"] = "word", ["excel"] = "excel",
        ["powerpoint"] = "powerpoint", ["outlook"] = "outlook", ["cmd"] = "command prompt", ["control panel"] = "control panel",
        ["system settings"] = "settings", ["windows settings"] = "settings", ["store"] = "microsoft store", ["teams"] = "microsoft teams",
        ["zoom"] = "zoom workplace",
    };

    /// <summary>Builds the index. Shell calls are made on one STA thread, the way the shell expects.</summary>
    public static Task<Apps> LoadAsync()
    {
        var done = new TaskCompletionSource<Apps>();
        var thread = new Thread(() =>
        {
            var apps = new Apps();
            try { apps.Load(); } catch (Exception e) { Native.Log("apps", e); }
            done.SetResult(apps);
        }) { IsBackground = true, Name = "Onyx apps" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    internal void Add(AppEntry e, bool shown = true)
    {
        var key = Router.Key(e.Name);
        // The Run box is refused everywhere (Safety), so it is no app either.
        if (key is "" or "run") return;
        // A shortcut knows its program, so it wins over the same name from the apps folder.
        if (index.TryGetValue(key, out var old) && old.Kind == "lnk" && e.Kind != "lnk") return;
        index[key] = e;
        if (shown && !Names.Contains(e.Name)) Names.Add(e.Name);
    }

    private void Load()
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
        };
        foreach (var root in roots.Where(Directory.Exists))
        {
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories).ToList(); }
            catch (Exception e) { Native.Log("start menu", e); continue; }
            foreach (var file in files)
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (Skip(name)) continue;
                if (file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    var target = Shortcut(file);
                    Add(new AppEntry(name, "lnk", file, target is null ? Path.GetFileName(file) : Path.GetFileName(target)));
                }
                // Steam, Epic and some installers put internet shortcuts (steam://rungameid/...) in the Start menu.
                // Plain web links (an installer's "Visit website") open by their exact name but stay out of the app list the AI sees.
                else if (file.EndsWith(".url", StringComparison.OrdinalIgnoreCase) && Link(file) is { } url)
                    Add(new AppEntry(name, "url", file, UrlShortcut.Program(url)), shown: !IsWeb(url.Scheme));
            }
        }
        foreach (var (name, id) in AppsFolder())
        {
            if (Skip(name)) continue;
            // Packaged apps have an AUMID with "!". Every other id (a program path, a desktop app ID, an installed web
            // app such as Chrome._crx_..., a Steam link) opens through shell:AppsFolder\<id>.
            if (id.Contains('!')) Add(new AppEntry(name, "store", id, id));
            else if (!index.ContainsKey(Router.Key(name)))
                Add(new AppEntry(name, "apps", id, id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetFileName(id) : null),
                    shown: !(Uri.TryCreate(id, UriKind.Absolute, out var u) && IsWeb(u.Scheme)));
        }
        if (!index.ContainsKey("file explorer")) Add(new AppEntry("File Explorer", "exe", "explorer.exe", "explorer.exe"));
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var (name, path) in new[]
        {
            ("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
            ("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            ("Downloads", Path.Combine(home, "Downloads")),
            ("Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
            ("Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)),
            ("Music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)),
        })
            // Windows can name a folder that OneDrive has moved.
            if (Settings.Shelf(path, name) is var folder && Directory.Exists(folder)) index[Router.Key(name)] = new AppEntry(name, "folder", folder, null);
        if (index.TryGetValue("videos", out var videos)) index["movies"] = videos;
        if (Native.DefaultBrowser() is { } browser) index["browser"] = new AppEntry(Path.GetFileNameWithoutExtension(browser), "exe", browser, Path.GetFileName(browser));
    }

    private static bool IsWeb(string scheme) => scheme is "http" or "https";

    /// <summary>The address in a .url file, or null.</summary>
    private static Uri? Link(string file)
    {
        try { return new FileInfo(file).Length < 64_000 ? UrlShortcut.Parse(File.ReadAllText(file)) : null; }
        catch (Exception e) { Native.Log("url shortcut", e); return null; }
    }

    private static bool Skip(string name) =>
        name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) || name.Contains("readme", StringComparison.OrdinalIgnoreCase);

    /// <summary>"Find" may still become "Find My Device".</summary>
    public bool Grows(string spoken) { var key = Router.Key(spoken); return index.Keys.Any(k => k.StartsWith(key + " ", StringComparison.Ordinal)); }

    /// <summary>
    /// Not a manual, a web link or a system console, which installers and Windows put next to the programs: "go to documentation"
    /// is a page. A link that starts a game is a program, and it is in the list of names.
    /// </summary>
    private bool Program(AppEntry e) => e.Kind is "folder" or "exe" || (Names.Contains(e.Name)
        && !((e.Kind == "apps" ? e.Target : e.Exe) is { } file && Papers.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)));
    private static readonly HashSet<string> Pc = new() { "this pc", "my pc", "computer", "my computer", "this computer" };
    private static readonly Regex Letter = new("^(?:my |the )?(?:(?:local )?(?:drive |disk )?([a-z])(?: drive| disk)?)$", RegexOptions.CultureInvariant);
    private static readonly string[] Papers = { ".url", ".txt", ".chm", ".pdf", ".htm", ".html", ".msc" };

    /// <summary>
    /// <c>Exact</c> is false when only the start of the name matched, as on the Mac, and for what is no program. An English name
    /// may be written in Arabic letters ("ديسكورد"); that counts only when a single program fits.
    /// </summary>
    public (AppEntry Entry, bool Exact)? Find(string spoken)
    {
        var key = Core.Names.English(spoken) ?? Router.Key(spoken).Replace(" folder", "");
        if ((Alias.TryGetValue(key, out var a) && index.TryGetValue(a, out var hit)) || index.TryGetValue(key, out hit)) return (hit, Program(hit));
        // Looked up each time: a stick may have come or gone. Not in the index, where "google drive" could be taken for one of them.
        if (Pc.Contains(key)) return (new AppEntry("This PC", "folder", "shell:MyComputerFolder", null), true);
        // "Open C" may be anything.
        if ((spoken.Contains(':') || key.Contains("drive") || key.Contains("disk")) && Letter.Match(key) is { Success: true } d && d.Groups[1].Value.ToUpperInvariant() is var letter && Environment.GetLogicalDrives().Contains(letter + @":\")) return (new AppEntry(letter + " drive", "folder", letter + @":\", null), true);
        var close = index.Where(p => p.Key.StartsWith(key + " ", StringComparison.Ordinal)).Select(p => p.Value).Distinct().ToList();
        if (close.Count == 1) return (close[0], false);
        return Core.Names.Pick(spoken, index.Concat(Alias.Where(p => index.ContainsKey(p.Value)).Select(p => KeyValuePair.Create(p.Key, index[p.Value]))).Where(p => Program(p.Value)));
    }

    /// <summary>
    /// The window in front is this app, by its program or its name. A program that open cannot know (a Store app, a link, a stub)
    /// and one that hands over to a running copy also count when the window's title carries the app's name.
    /// </summary>
    internal static bool InFront(AppEntry e, string frontExe, string frontName, string title = "")
    {
        if (e.Kind == "folder") return frontExe.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase);
        var name = Router.Key(e.Name);
        return Launch.AlreadyFront(e.Kind, e.Exe, frontExe) || Router.Key(frontName) == name || Router.Key(Path.GetFileNameWithoutExtension(frontExe)) == name
            || $" {Router.Key(title)} ".Contains($" {name} ", StringComparison.Ordinal);
    }

    /// <summary>
    /// Opens or brings forward the app, and returns once it is in front. Returns at once when the app is already the front
    /// app. A miss after three seconds, or six while it still loads: the next step must not act on the window that is still there.
    /// </summary>
    public async Task Open(AppEntry e, CancellationToken token)
    {
        // "Open Downloads" and "open File Explorer" mean a new window, whatever Explorer shows now.
        if (Front.Current() is { } current && !current.Exe.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) && (InFront(e, current.Exe, current.Name) || Own(e, current))) return;
        // Only a folder has several windows that look alike.
        var there = e.Kind == "folder" ? Capture.Open().Select(w => w.Id).ToHashSet() : null;
        var before = Native.GetForegroundWindow();
        int? pid = null;
        // Like the Mac, an app that runs already comes to the front instead of starting again. Folders always open.
        var window = e.Kind is "folder" or "store" or "url" ? null : Running(e.Exe);
        if (window is { } w && w != 0) await Native.RaiseAsync(w);
        else
        {
            // Started moments ago and no window yet: starting it again would give two copies. One that sits in the tray does need it.
            if (!starting.TryGetValue(e, out var s) || Environment.TickCount64 - s.At >= 30_000 || s.Begun.IsFaulted || (window is null && s.Begun.IsCompleted))
                starting[e] = s = (Task.Run(() => Begin(e)), Environment.TickCount64);
            // Windows once took 24 seconds to say that it had started one. The window can be there long before.
            if (await Task.WhenAny(s.Begun, Task.Delay(BeginMs, token)) == s.Begun) pid = await s.Begun;
        }
        await Arrive(e, pid, before, token, there);
        starting.Remove(e);
    }

    /// <summary>Apps that were started and have not come to the front yet.</summary>
    private readonly Dictionary<AppEntry, (Task<int?> Begun, long At)> starting = new();
    /// <summary>How long a start waits for the answer of Windows before it looks for the window without it.</summary>
    internal const int BeginMs = 1000;

    /// <summary>Starts it and returns its process ID when Windows reports one. A field, so that a check can count without starting anything.</summary>
    internal Func<AppEntry, int?> Begin = e => e.Kind == "store" ? Activate(e.Target) : Shell(e.Kind == "apps" ? "shell:AppsFolder\\" + e.Target : e.Target);

    /// <summary>Waits until the app is in front of the window that was there before.</summary>
    /// <param name="there">For a folder: the windows that were open before.</param>
    internal static async Task Arrive(AppEntry e, int? pid, nint before, CancellationToken token, HashSet<int>? there = null)
    {
        var clock = Stopwatch.StartNew();
        long raised = 0;
        nint checkedWindow = 0;
        while (clock.ElapsedMilliseconds < 3000 || (clock.ElapsedMilliseconds < 6000 && Loads(pid)))
        {
            token.ThrowIfCancellationRequested();
            var now = Front.Current();
            // Each new front window is judged once; the process tree is read only then.
            if (now is not null && now.Hwnd != checkedWindow)
            {
                checkedWindow = now.Hwnd;
                IReadOnlyCollection<int> line = pid is null ? Array.Empty<int>() : Lineage(now);
                // The window from before counts only for sure: a Store app that was in front all along gives its own process.
                if (now.Hwnd == before ? pid is { } p && line.Contains(p) : Launch.Arrived(e.Kind, e.Exe, pid, now.Exe, line) || Own(e, now)) return;
            }
            // Windows may start the app behind the front one. Bring its window up once it is there.
            if (clock.ElapsedMilliseconds - raised >= 200)
            {
                raised = clock.ElapsedMilliseconds;
                var w = Running(e.Exe) is { } main && main != 0 ? main : Behind(e, there);
                if (w != 0 && w != Native.GetForegroundWindow()) await Native.RaiseAsync(w);
            }
            await Task.Delay(20, token);
        }
        // The same window as before, or one that came up under another name at first.
        if (Front.Current() is not { } last || !InFront(e, last.Exe, last.Name, last.Title)) throw new Miss($"{e.Name} is not in front yet. It may still be starting.");
    }

    /// <summary>Its window belongs to a helper that it started, as Steam's does to steamwebhelper.exe. The title has to carry its name, too: a game that Steam started is not Steam.</summary>
    private static bool Own(AppEntry e, Front f) => Helps(e, f.Exe) && InFront(e, f.Exe, f.Name, f.Title) && Started(e, Lineage(f).Select(p => Launch.FileName(Native.ExePath(p) ?? "")));
    /// <param name="line">The programs of the window's process and of its parents.</param>
    internal static bool Started(AppEntry e, IEnumerable<string> line) => line.Contains(Launch.FileName(e.Exe!), StringComparer.OrdinalIgnoreCase);
    private static bool Helps(AppEntry e, string exe) => e.Kind is not ("folder" or "store" or "url") && e.Exe is { } own && own.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !Launch.IsStub(own) && !exe.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>A window of the app that <see cref="Running"/> cannot know: a new one of a folder, or a helper's. 0: none.</summary>
    private static nint Behind(AppEntry e, HashSet<int>? there)
    {
        if (e.Kind != "folder" && !Helps(e, "")) return 0;
        return Capture.Open().Where(w => there?.Contains(w.Id) != true).Select(w => Front.Of(w.Id)).FirstOrDefault(f => f is not null && (e.Kind == "folder" ? InFront(e, f.Exe, f.Name) : Own(e, f)))?.Hwnd ?? 0;
    }

    /// <summary>The program that was started runs and has no window yet: a slow start, which another turn of the AI does not make faster.</summary>
    private static bool Loads(int? pid)
    {
        if (pid is not { } id) return false;
        try { using var p = Process.GetProcessById(id); return !p.HasExited && p.MainWindowHandle == 0; }
        // It ended, or it belongs to an administrator.
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>The main window of a running copy of this program. Null when none runs, 0 when none has a window.</summary>
    private static nint? Running(string? exe)
    {
        if (exe is null || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || exe.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) || Launch.IsStub(exe)) return null;
        nint? found = null;
        try
        {
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
                using (p)
                {
                    if (p.MainWindowHandle != 0 && Native.IsWindowVisible(p.MainWindowHandle)) return p.MainWindowHandle;
                    found = 0;
                }
        }
        catch (Exception e) { Native.Log("running", e); }
        return found;
    }

    /// <summary>
    /// Opens a file, folder, shortcut or web address the way a double click would. Returns the started process's ID
    /// when Windows reports one (programs and most shortcuts; not addresses or apps that hand off to a running copy).
    /// </summary>
    public static int? Shell(string target)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            try { return p?.Id; } catch (InvalidOperationException) { return null; }
        }
        catch (Exception e) { Native.Log("shell", e); throw new Miss("Windows could not open that."); }
    }

    // ---- the process tree ----------------------------------------------------------------------------------------

    /// <summary>The front window's process and app process, then their parents up to six levels, nearest first.</summary>
    private static List<int> Lineage(Front f)
    {
        var list = new List<int>();
        var parents = Parents();
        foreach (var start in new[] { f.Pid, f.AppPid }.Distinct())
        {
            var pid = start;
            for (int depth = 0; depth < 7 && pid > 4 && !list.Contains(pid); depth++)
            {
                list.Add(pid);
                if (!parents.TryGetValue(pid, out pid)) break;
            }
        }
        return list;
    }

    private const uint TH32CS_SNAPPROCESS = 0x2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32W
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public nint th32DefaultHeapID;      // ULONG_PTR
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(nint snapshot, ref PROCESSENTRY32W entry);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(nint snapshot, ref PROCESSENTRY32W entry);

    /// <summary>Process ID to parent process ID, from one snapshot of all processes.</summary>
    private static Dictionary<int, int> Parents()
    {
        var map = new Dictionary<int, int>();
        var snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snap == -1 || snap == 0) return map;
        try
        {
            var entry = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };
            for (var ok = Process32FirstW(snap, ref entry); ok; ok = Process32NextW(snap, ref entry))
                map[(int)entry.th32ProcessID] = (int)entry.th32ParentProcessID;
        }
        catch (Exception e) { Native.Log("process tree", e); }
        finally { Native.CloseHandle(snap); }
        return map;
    }

    // ---- COM by hand -------------------------------------------------------------------------------------------

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(nint pbc, ref Guid bhid, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint sigdn, out nint name);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(IShellItem other, uint hint, out int order);
    }

    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumShellItems
    {
        [PreserveSig] int Next(uint count, out IShellItem item, out uint fetched);
        void Skip(uint count);
        void Reset();
        void Clone(out IEnumShellItems copy);
    }

    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        void ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId, [MarshalAs(UnmanagedType.LPWStr)] string? arguments, int options, out uint processId);
        void ActivateForFile([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId, nint itemArray, [MarshalAs(UnmanagedType.LPWStr)] string verb, out uint processId);
        void ActivateForProtocol([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId, nint itemArray, out uint processId);
    }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, nint findData, uint flags);
    }

    [DllImport("shell32.dll", PreserveSig = false)]
    private static extern void SHGetKnownFolderItem(ref Guid folder, uint flags, nint token, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object item);

    private static readonly Guid AppsFolderId = new("1e87508d-89c2-42f0-8a7e-645a0f50ca58");
    private static readonly Guid EnumItems = new("94f60519-2850-4924-aa5a-d15e84868039");
    private static readonly Guid ShellLinkClass = new("00021401-0000-0000-C000-000000000046");
    private static readonly Guid ActivationManagerClass = new("45BA127D-10A8-46EA-8AB7-56EA9078943C");
    private const uint SIGDN_NORMALDISPLAY = 0, SIGDN_PARENTRELATIVEPARSING = 0x80018001;

    /// <summary>The program a shortcut starts, or null (for example an installer-advertised shortcut).</summary>
    private static string? Shortcut(string file)
    {
        object? link = null;
        try
        {
            link = Activator.CreateInstance(Type.GetTypeFromCLSID(ShellLinkClass)!);
            ((IPersistFile)link!).Load(file, 0);
            var sb = new StringBuilder(1024);
            ((IShellLinkW)link).GetPath(sb, sb.Capacity, 0, 0);
            var path = sb.ToString();
            return path.Length > 0 ? path : null;
        }
        catch (Exception e) { Native.Log("shortcut", e); return null; }
        finally { if (link is not null) Marshal.ReleaseComObject(link); }
    }

    private static string? Name(IShellItem item, uint kind)
    {
        try
        {
            item.GetDisplayName(kind, out var p);
            try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
        }
        catch (Exception e) { Native.Log("display name", e); return null; }
    }

    /// <summary>Every app in shell:AppsFolder: its shown name and its parsing name (the AUMID for Store apps).</summary>
    private static List<(string Name, string Id)> AppsFolder()
    {
        var list = new List<(string, string)>();
        try
        {
            var folder = AppsFolderId; var shellItem = typeof(IShellItem).GUID;
            SHGetKnownFolderItem(ref folder, 0, 0, ref shellItem, out var o);
            var root = (IShellItem)o;
            var bhid = EnumItems; var iid = typeof(IEnumShellItems).GUID;
            root.BindToHandler(0, ref bhid, ref iid, out var e);
            var items = (IEnumShellItems)e;
            while (items.Next(1, out var item, out var fetched) == 0 && fetched == 1)
            {
                if (Name(item, SIGDN_NORMALDISPLAY) is { Length: > 0 } name && Name(item, SIGDN_PARENTRELATIVEPARSING) is { Length: > 0 } id) list.Add((name, id));
                Marshal.ReleaseComObject(item);
                if (list.Count > 2000) break;
            }
            Marshal.ReleaseComObject(items);
            Marshal.ReleaseComObject(root);
        }
        catch (Exception ex) { Native.Log("apps folder", ex); }
        return list;
    }

    /// <summary>Starts a Store app by its AUMID and returns its process ID.</summary>
    private static int? Activate(string aumid)
    {
        object? manager = null;
        try
        {
            manager = Activator.CreateInstance(Type.GetTypeFromCLSID(ActivationManagerClass)!);
            ((IApplicationActivationManager)manager!).ActivateApplication(aumid, null, 0, out var pid);
            return (int)pid;
        }
        catch (Exception e)
        {
            Native.Log("activate", e);
            // The shell can start it too.
            Shell("shell:AppsFolder\\" + aumid);
            return null;
        }
        finally { if (manager is not null) Marshal.ReleaseComObject(manager); }
    }
}
