using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using Onyx.Core;

namespace Onyx.App;

/// <summary>What the files of the PC are asked and told. Every method blocks, so none runs on the window's thread. Which paths are allowed is for <see cref="Reach"/> to say.</summary>
internal static class Disk
{
    /// <summary>What lies in a folder, or the one file.</summary>
    /// <param name="Links">Links and junctions in it. Nothing behind them is counted, and nothing follows them.</param>
    /// <param name="Shut">Folders that Windows does not let be read.</param>
    internal sealed record Contents(IReadOnlyList<string> Files, IReadOnlyList<string> Folders, long Bytes, DateTime Newest, DateTime Made, IReadOnlyList<string> Links, int Shut)
    {
        public string Size(bool aloud = false) => Filing.Size(Files.Count, Bytes, aloud);
        /// <summary>Nothing came, went or was written since.</summary>
        public bool Same(Contents o) => Bytes == o.Bytes && Newest == o.Newest && Made == o.Made && Links.Count == o.Links.Count && Shut == o.Shut && Files.ToHashSet().SetEquals(o.Files) && Folders.ToHashSet().SetEquals(o.Folders);
    }

    // ---- where things are --------------------------------------------------------------------------------------

    /// <summary>Where Onyx may touch files on this PC.</summary>
    public static Reach Reach(Settings settings)
    {
        static string Special(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        var home = Settings.Home;
        var real = home == Special(Environment.SpecialFolder.UserProfile);
        var shut = new[]
        {
            Special(Environment.SpecialFolder.Windows), Special(Environment.SpecialFolder.ProgramFiles), Special(Environment.SpecialFolder.ProgramFilesX86), Special(Environment.SpecialFolder.CommonApplicationData),
            Settings.Folder, Settings.LocalFolder, Settings.Shared, Settings.Site, Easel.Pictures, settings.Taiba, AppContext.BaseDirectory, Path.Combine(home, "Apps"), Path.Combine(home, "OnyxTools"),
        };
        var kept = !real ? Array.Empty<string>() : new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }.Select(n => Environment.GetEnvironmentVariable(n) ?? "")
            .Concat(new[] { Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyMusic }.Select(Special));
        return new(home, Settings.Shelves, !real ? Array.Empty<string>() : DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable && d.IsReady).Select(d => d.Name).ToList(), Whole(shut), Whole(kept));

        // One of them may be a link itself. Then both ends count.
        static IReadOnlyList<string> Whole(IEnumerable<string> paths) => paths.Where(Path.IsPathFullyQualified).SelectMany(p => new[] { p, Real(p) ?? p }).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>It lies in a folder of OneDrive, so what happens to it here happens in the cloud too.</summary>
    public static bool Cloud(string path) => path.Split('\\').Any(p => p.Equals("OneDrive", StringComparison.OrdinalIgnoreCase) || p.StartsWith("OneDrive - ", StringComparison.OrdinalIgnoreCase))
        || new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }.Select(Environment.GetEnvironmentVariable).Any(r => r is { Length: > 0 } && (Core.Reach.In(path, r) || Real(r) is { } real && Core.Reach.In(path, real)));

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint how, uint flags, nint like);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern uint GetFinalPathNameByHandleW(Microsoft.Win32.SafeHandles.SafeFileHandle file, StringBuilder path, uint size, uint flags);

    /// <summary>The path after every link, junction, short name and made-up drive in it, or null when there is nothing.</summary>
    public static string? Real(string path)
    {
        // No right to read is asked for, so a file that is in use and one that only lies in the cloud answer too.
        using var file = CreateFileW(path, 0, 7, 0, 3, 0x02000000, 0);
        var name = new StringBuilder(2048);
        if (file.IsInvalid || GetFinalPathNameByHandleW(file, name, 2048, 0) is 0 or >= 2048) return null;
        var real = name.ToString();
        return real.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\\" + real[8..] : real.StartsWith(@"\\?\", StringComparison.Ordinal) ? real[4..] : real;
    }

    /// <summary>It is what its path says, and no link leads there.</summary>
    public static bool Straight(string path) => Real(path) is { } real && string.Equals(real.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    /// <summary>A link, a junction or another disk in a folder. A file of OneDrive has the same mark, and is none.</summary>
    private static bool Link(FileSystemInfo info) => info.Attributes.HasFlag(FileAttributes.ReparsePoint) && !Straight(info.FullName);

    private static readonly EnumerationOptions Plain = new() { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System }, All = new() { IgnoreInaccessible = false, AttributesToSkip = 0 };

    /// <summary>
    /// What <paramref name="wanted"/> takes, from the shelves, the home folder and the first levels of the drives. The nearest come first.
    /// </summary>
    /// <param name="ms">A slow disk must not hold up a request. What was found by then counts, and Late says that there can be more.</param>
    public static (IReadOnlyList<(string Path, bool Folder)> Found, bool Late) Search(Reach reach, Func<string, bool, bool> wanted, CancellationToken token, int ms)
    {
        var clock = Stopwatch.StartNew();
        var (found, had, seen, queue) = (new List<(string, bool)>(), new HashSet<string>(StringComparer.OrdinalIgnoreCase), new HashSet<string>(StringComparer.OrdinalIgnoreCase), new Queue<(string Path, int Levels)>());
        void Begin(string root, int levels)
        {
            if (!Directory.Exists(root) || reach.Closed(root) is not null) return;
            if (Path.GetFileName(root) is { Length: > 0 } name && wanted(name, true) && had.Add(root)) found.Add((root, true));
            queue.Enqueue((root, levels));
        }
        foreach (var shelf in reach.Shelves) Begin(shelf, 4);
        foreach (var kept in reach.Kept.Where(k => !reach.Shelves.Contains(k, StringComparer.OrdinalIgnoreCase))) Begin(kept, 3);
        queue.Enqueue((reach.Home, 2));
        foreach (var drive in reach.Drives) queue.Enqueue((drive, 2));
        while (queue.TryDequeue(out var next) && clock.ElapsedMilliseconds < ms)
        {
            token.ThrowIfCancellationRequested();
            if (!seen.Add(next.Path)) continue;
            try
            {
                foreach (var info in new DirectoryInfo(next.Path).EnumerateFileSystemInfos("*", Plain))
                {
                    if (reach.Closed(info.FullName) is not null || Link(info)) continue;
                    var folder = info is DirectoryInfo;
                    if (wanted(info.Name, folder) && had.Add(info.FullName)) found.Add((info.FullName, folder));
                    if (folder && next.Levels > 1) queue.Enqueue((info.FullName, next.Levels - 1));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return (found, queue.Count > 0);
    }

    /// <summary>Counts it, hidden files too.</summary>
    public static Contents Read(string path, CancellationToken token)
    {
        var (files, folders, links, bytes, shut) = (new List<string>(), new List<string>(), new List<string>(), 0L, 0);
        if (File.Exists(path)) { var one = new FileInfo(path); return new(new[] { path }, folders, one.Length, one.LastWriteTimeUtc, one.CreationTimeUtc, links, 0); }
        var top = new DirectoryInfo(path);
        var newest = top.LastWriteTimeUtc;
        var open = new Stack<DirectoryInfo>(new[] { top });
        while (open.TryPop(out var folder))
        {
            token.ThrowIfCancellationRequested();
            folders.Add(folder.FullName);
            try
            {
                foreach (var info in folder.EnumerateFileSystemInfos("*", All))
                {
                    if (Link(info)) { links.Add(info.FullName); continue; }
                    if (info.LastWriteTimeUtc > newest) newest = info.LastWriteTimeUtc;
                    if (info is DirectoryInfo below) open.Push(below); else { files.Add(info.FullName); bytes += ((FileInfo)info).Length; }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { shut++; }
        }
        return new(files, folders, bytes, newest, top.CreationTimeUtc, links, shut);
    }

    // ---- a zip -------------------------------------------------------------------------------------------------

    /// <summary>Packs it beside itself. The name shows only once everything is in it and was counted again; before that nothing stays.</summary>
    /// <returns>Its path, which is another one when the name was taken.</returns>
    public static string Zip(string path, string title, Contents holds, Reach reach, CancellationToken token)
    {
        if (holds.Shut > 0) throw new Miss("Windows does not let me read all of it, so I made no zip.");
        var beside = Path.GetDirectoryName(path)!;
        var part = Path.Combine(beside, $"{title}.{Guid.NewGuid():N}.part");
        if (reach.Refuse(part) is { } no) throw new Refused($"I make no zip there: {no}.");
        var made = false;
        try
        {
            var folder = Directory.Exists(path);
            string Inside(string file) => folder ? Path.GetFileName(path) + "/" + Path.GetRelativePath(path, file).Replace('\\', '/') : Path.GetFileName(file);
            var full = holds.Files.Concat(holds.Folders).Select(Path.GetDirectoryName).ToHashSet();
            var empty = holds.Folders.Where(f => !full.Contains(f)).ToList();
            using (var file = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                made = true;
                using var zip = new ZipArchive(file, ZipArchiveMode.Create);
                foreach (var f in empty) zip.CreateEntry(f == path ? Path.GetFileName(path) + "/" : Inside(f) + "/");
                foreach (var f in holds.Files)
                {
                    var entry = zip.CreateEntry(Inside(f), CompressionLevel.Fastest);
                    try
                    {
                        // A document that is open in Word can be read this way too.
                        using var from = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 17);
                        if (File.GetLastWriteTime(f) is { Year: >= 1980 and < 2108 } at) entry.LastWriteTime = at;
                        using var to = entry.Open();
                        var some = new byte[1 << 17];
                        for (int n; (n = from.Read(some)) > 0;) { token.ThrowIfCancellationRequested(); to.Write(some, 0, n); }
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new Miss($"I could not read {Path.GetFileName(f)}, so I made no zip."); }
                }
            }
            using (var zip = ZipFile.OpenRead(part))
                if (zip.Entries.Count != holds.Files.Count + empty.Count) throw new Miss("The zip did not hold everything, so I threw it away.");
            for (int n = 1; n < 100; n++)
            {
                var to = Path.Combine(beside, n == 1 ? title + ".zip" : $"{title} ({n}).zip");
                if (Path.Exists(to)) continue;
                // Never over another file, also not one that came this moment.
                try { File.Move(part, to, overwrite: false); return to; }
                catch (IOException) when (Path.Exists(to)) { }
            }
            throw new Miss("There are too many files with that name.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new Miss($"I could not write the zip there: {Reason(e)}."); }
        finally { if (made && File.Exists(part)) try { File.Delete(part); } catch (IOException) { } }
    }

    /// <summary>There is no room left on the disk.</summary>
    internal static bool Full(Exception e) => e.HResult is unchecked((int)0x80070070) or unchecked((int)0x80070027);

    private static string Reason(Exception e) => e.HResult switch
    {
        unchecked((int)0x80070020) or unchecked((int)0x80070021) => "it is in use",
        _ when Full(e) => "the disk is full",
        unchecked((int)0x80070091) => "something new is in it",
        _ => e is UnauthorizedAccessException ? "it is running or Windows protects it" : "Windows did not let me",
    };

    // ---- for good ----------------------------------------------------------------------------------------------

    /// <summary>
    /// Deletes exactly what <paramref name="holds"/> lists, for good. What came into the folder since stays, and so does the folder around it.
    /// The way is looked at for each of them, as it can turn into a link meanwhile.
    /// shortcut: one that does so between that look and the deletion, some microseconds, is not noticed; delete each by its handle if another program ever fights over it.
    /// </summary>
    /// <returns>What stayed, each with the reason.</returns>
    public static IReadOnlyList<(string Path, string Why)> Erase(Contents holds, Func<bool> stopped)
    {
        var stayed = new List<(string, string)>();
        void Try(string path, Action<string> delete)
        {
            if (Path.Exists(path) && !Straight(path)) { stayed.Add((path, "a link leads there now")); return; }
            try
            {
                if (File.GetAttributes(path) is var a && a.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(path, a & ~FileAttributes.ReadOnly);
                delete(path);
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { stayed.Add((path, Reason(e))); }
        }
        foreach (var f in holds.Files)
        {
            if (stopped()) { stayed.Add((f, "you stopped me")); continue; }
            Try(f, File.Delete);
        }
        // The deepest first. One that still holds something stays, and that is told once, by what it holds.
        foreach (var f in holds.Folders.OrderByDescending(f => f.Length))
        {
            if (stopped()) { if (stayed.Count == 0) stayed.Add((f, "you stopped me")); break; }
            try { Try(f, d => Directory.Delete(d, recursive: false)); }
            finally { if (stayed.Count > 1 && stayed[^1].Item1 == f) stayed.RemoveAt(stayed.Count - 1); }
        }
        return stayed;
    }

    // ---- the Recycle Bin ---------------------------------------------------------------------------------------

    /// <summary>
    /// Why Windows would not keep this in the Recycle Bin, as far as its settings tell, or null. It would delete it for good instead. <see cref="Recycle"/> asks Windows itself once more.
    /// </summary>
    public static string? NoBin(string path, long bytes)
    {
        var root = Path.GetPathRoot(path)!;
        if (new DriveInfo(root).DriveType != DriveType.Fixed) return "that drive has no Recycle Bin";
        using var policy = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer");
        if (policy?.GetValue("NoRecycleFiles") is int and not 0) return "the Recycle Bin is switched off";
        var volume = new StringBuilder(64);
        if (!GetVolumeNameForVolumeMountPointW(root, volume, 64)) return "Windows does not tell which drive that is";
        // Without a setting of its own Windows takes some percent of the drive, and says itself when something is too big.
        using var bin = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\" + volume.ToString()[(volume.ToString().IndexOf('{'))..].TrimEnd('\\'));
        return Full(bin?.GetValue("NukeOnDelete") as int?, bin?.GetValue("MaxCapacity") as int?, bytes);
    }

    /// <param name="most">In megabytes.</param>
    internal static string? Full(int? off, int? most, long bytes) => off is not (null or 0) ? "the Recycle Bin of that drive is switched off" : most is { } mb && bytes > (long)mb << 20 ? "it is too big for the Recycle Bin" : null;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetVolumeNameForVolumeMountPointW(string root, StringBuilder name, int size);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] private static extern void SHCreateItemFromParsingName(string path, nint context, in Guid kind, [MarshalAs(UnmanagedType.Interface)] out IItem item);

    /// <summary>Puts it into the Recycle Bin, or does nothing: never deletes for good. Null, or why it did not.</summary>
    /// <param name="where">What it became in there.</param>
    public static string? Recycle(string path, out string? where)
    {
        string? why = null, there = null;
        // The shell wants a thread of this kind, and shows nothing on it.
        var thread = new Thread(() =>
        {
            IOperation? work = null;
            try
            {
                work = (IOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09"))!)!;
                // Undo, no window of any kind, into the bin, and stop at the first thing that fails.
                work.SetOperationFlags(0x40 | 0x4 | 0x10 | 0x400 | 0x200 | 0x00080000 | 0x00100000);
                SHCreateItemFromParsingName(path, 0, new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), out var item);
                var watch = new Watch();
                work.DeleteItem(item, watch);
                var hr = work.PerformOperations();
                work.GetAnyOperationsAborted(out var aborted);
                there = watch.There;
                why = watch.Never ? "Windows would delete it for good instead" : hr < 0 || aborted || watch.Failed < 0 ? "something in it is in use, or Windows protects it" : null;
            }
            catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or InvalidCastException) { Native.Log("recycle", e); why = "Windows did not let me"; }
            finally { if (work is not null) Marshal.FinalReleaseComObject(work); }
        }) { IsBackground = true, Name = "recycle" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        where = there;
        return why;
    }

    /// <summary>Hears of each thing before Windows deletes it.</summary>
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class Watch : IProgress
    {
        public bool Never;
        public int Failed;
        public string? There;
        /// <summary>Windows says whether it goes to the bin. If not, this stops it.</summary>
        public int PreDeleteItem(uint flags, IItem item)
        {
            if ((flags & 0x80) != 0) return 0;
            Never = true;
            return unchecked((int)0x80004004);
        }
        public int PostDeleteItem(uint flags, IItem item, int result, IItem? made)
        {
            if (result < 0) Failed = result;
            if (made is not null) { made.GetDisplayName(0x80058000, out var name); There = name; }
            return 0;
        }
        public int StartOperations() => 0;
        public int FinishOperations(int result) => 0;
        public int PreRenameItem(uint flags, IItem item, string? name) => 0;
        public int PostRenameItem(uint flags, IItem item, string? name, int result, IItem? made) => 0;
        public int PreMoveItem(uint flags, IItem item, IItem to, string? name) => 0;
        public int PostMoveItem(uint flags, IItem item, IItem to, string? name, int result, IItem? made) => 0;
        public int PreCopyItem(uint flags, IItem item, IItem to, string? name) => 0;
        public int PostCopyItem(uint flags, IItem item, IItem to, string? name, int result, IItem? made) => 0;
        public int PreNewItem(uint flags, IItem to, string? name) => 0;
        public int PostNewItem(uint flags, IItem to, string? name, string? like, uint attributes, int result, IItem? made) => 0;
        public int UpdateProgress(uint total, uint done) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IItem
    {
        void BindToHandler(nint context, in Guid handler, in Guid kind, out nint to);
        void GetParent(out IItem parent);
        [PreserveSig] int GetDisplayName(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string? name);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(IItem other, uint hint, out int order);
    }

    [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IProgress
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int result);
        [PreserveSig] int PreRenameItem(uint flags, IItem item, [MarshalAs(UnmanagedType.LPWStr)] string? name);
        [PreserveSig] int PostRenameItem(uint flags, IItem item, [MarshalAs(UnmanagedType.LPWStr)] string? name, int result, IItem? made);
        [PreserveSig] int PreMoveItem(uint flags, IItem item, IItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name);
        [PreserveSig] int PostMoveItem(uint flags, IItem item, IItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, int result, IItem? made);
        [PreserveSig] int PreCopyItem(uint flags, IItem item, IItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name);
        [PreserveSig] int PostCopyItem(uint flags, IItem item, IItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, int result, IItem? made);
        [PreserveSig] int PreDeleteItem(uint flags, IItem item);
        [PreserveSig] int PostDeleteItem(uint flags, IItem item, int result, IItem? made);
        [PreserveSig] int PreNewItem(uint flags, IItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name);
        [PreserveSig] int PostNewItem(uint flags, IItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, [MarshalAs(UnmanagedType.LPWStr)] string? like, uint attributes, int result, IItem? made);
        [PreserveSig] int UpdateProgress(uint total, uint done);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }

    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOperation
    {
        void Advise(IProgress sink, out uint cookie);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
        void SetProgressDialog(nint dialog);
        void SetProperties(nint properties);
        void SetOwnerWindow(nint owner);
        void ApplyPropertiesToItem(IItem item);
        void ApplyPropertiesToItems(nint items);
        void RenameItem(IItem item, [MarshalAs(UnmanagedType.LPWStr)] string name, IProgress? sink);
        void RenameItems(nint items, [MarshalAs(UnmanagedType.LPWStr)] string name);
        void MoveItem(IItem item, IItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, IProgress? sink);
        void MoveItems(nint items, IItem to);
        void CopyItem(IItem item, IItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, IProgress? sink);
        void CopyItems(nint items, IItem to);
        void DeleteItem(IItem item, IProgress? sink);
        void DeleteItems(nint items);
        void NewItem(IItem to, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string? like, IProgress? sink);
        [PreserveSig] int PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }
}
