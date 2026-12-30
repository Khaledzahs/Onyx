using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.Core.Identifiers;
using FlaUI.UIA3;
using Onyx.Core;

namespace Onyx.App;

internal sealed record Item(Target Target, AutomationElement Element);

internal sealed record Shot(Front Front, RectD Window, IReadOnlyList<Item> Items, bool Complete, double Ms)
{
    public int Pid => Front.Pid;
    public string App => Front.Name;
    public string Bundle => Front.Exe;
    public IReadOnlyList<Target> Targets { get; } = Items.Select(i => i.Target).ToList();
    /// <summary>
    /// False when only the title bar and window buttons answered. Browsers and Electron apps count only once a web page
    /// Document with children is there: before that, the page has not turned on UI Automation yet.
    /// </summary>
    public bool HasPage => Web ? WebReady : Items.Any(i => i.Target.Role != "menu" && i.Target.Role != "window button");
    /// <summary>Chrome or Gecko parts were seen: a browser, an Electron app or a web view.</summary>
    public bool Web { get; init; }
    /// <summary>A web page Document with at least one child was seen.</summary>
    public bool WebReady { get; init; }
    /// <summary>The app runs as administrator, so Windows hides and blocks it.</summary>
    public bool Blocked { get; init; }
    /// <summary>The app did not answer at all, so nobody knows what the window holds.</summary>
    public bool Silent { get; init; }
}

/// <summary>
/// Reads the front window through UI Automation (the Windows twin of Screen.swift).
/// Every call is blocking and must run off the UI thread: UI Automation may call back into Onyx's own windows.
/// </summary>
internal sealed class Screen : IDisposable
{
    // Mac: 300 ms, 3000 nodes, 260 controls. UI Automation costs one cross-process call per node with children,
    // so the time budget is longer here.
    public const int ScanBudgetMs = 800, MostNodes = 3000, MostItems = 260;
    /// <summary>Children of one control that a read and the quick check look at.</summary>
    private const int MostKids = 400, CheckKids = 120;

    /// <summary>
    /// UI Automation limits. A hung app must not hang Onyx: one call waits at most this long, and a read stops after
    /// <see cref="MostTimeouts"/> calls ran out of time.
    /// </summary>
    public const int TransactionMs = 400, ConnectionMs = 500, MostTimeouts = 2;

    private readonly UIA3Automation automation = new();
    private readonly CacheRequest cache;
    /// <summary>Only what the quick settle check needs: three properties, so each call to the app carries less.</summary>
    private readonly CacheRequest light;
    private readonly ConditionBase controls;
    private readonly ITreeWalker walker;
    private readonly int self = Environment.ProcessId;
    private readonly PropertyId toggleState, isSelected, valueId;

    /// <summary>Time-outs in the read that runs on this thread. Every read runs on one worker thread from start to end.</summary>
    [ThreadStatic] private static int timeouts;
    /// <summary>Looks that brought nothing, for any reason. A part of the page that failed is not an empty one.</summary>
    [ThreadStatic] private static int failures;
    /// <summary>Those of them where the control did not just go away, so something that shows may be missing.</summary>
    [ThreadStatic] private static int missing;

    private static readonly HashSet<string> WindowButtons = new(StringComparer.OrdinalIgnoreCase)
    {
        "Minimize", "Maximize", "Restore", "Close", "MinimizeButton", "MaximizeButton", "RestoreButton", "CloseButton",
    };

    // Children of these are never controls of their own, so reading them only costs time.
    private static readonly HashSet<ControlType> Leaves = new()
    {
        ControlType.Text, ControlType.Edit, ControlType.Hyperlink, ControlType.CheckBox, ControlType.RadioButton, ControlType.Button,
        ControlType.Image, ControlType.ScrollBar, ControlType.Thumb, ControlType.ProgressBar, ControlType.Slider, ControlType.Separator,
    };

    public Screen()
    {
        // Made on a worker (MTA) thread by Engine; every call after that also runs on worker threads.
        automation.ConnectionTimeout = TimeSpan.FromMilliseconds(ConnectionMs);
        automation.TransactionTimeout = TimeSpan.FromMilliseconds(TransactionMs);
        var lib = automation.PropertyLibrary;
        var e = lib.Element;
        controls = new PropertyCondition(e.IsControlElement, true);
        toggleState = lib.Toggle.ToggleState;
        isSelected = lib.SelectionItem.IsSelected;
        valueId = lib.Value.Value;
        // Element and Children: one cross-process call brings an element and its children's properties, so the walk
        // reads every second level from the cache.
        cache = new CacheRequest { TreeScope = TreeScope.Element | TreeScope.Children, AutomationElementMode = AutomationElementMode.Full, TreeFilter = controls };
        foreach (var p in new[]
        {
            e.ControlType, e.Name, e.BoundingRectangle, e.IsEnabled, e.IsOffscreen, e.HelpText, e.IsPassword, e.FrameworkId, e.AriaRole, e.AutomationId, e.ProcessId,
            toggleState, isSelected, lib.PatternAvailability.IsTextPatternAvailable, e.IsKeyboardFocusable, e.AriaProperties, e.RuntimeId,
        })
            cache.Add(p);
        walker = automation.TreeWalkerFactory.GetControlViewWalker();
        light = new CacheRequest { TreeScope = TreeScope.Element | TreeScope.Children, AutomationElementMode = AutomationElementMode.Full, TreeFilter = controls };
        foreach (var p in new[] { e.ControlType, e.Name, e.IsOffscreen, e.IsPassword, lib.Value.Value, toggleState, isSelected }) light.Add(p);
    }

    public void Dispose() => automation.Dispose();

    // ---- the screen reader flag ---------------------------------------------------------------------------------

    private const uint SPI_GETSCREENREADER = 0x0046, SPI_SETSCREENREADER = 0x0047, SPIF_SENDCHANGE = 0x0002;

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfoGet(uint action, uint param, out int value, uint winIni);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfoSet(uint action, uint param, nint value, uint winIni);

    /// <summary>1 while the flag is on because Onyx turned it on.</summary>
    private static int screenReaderOn;

    static Screen()
    {
        // A normal exit and a crash both put the flag back. A killed process cannot; the flag is set without
        // SPIF_UPDATEINIFILE, so it is not saved and ends with the Windows session at the latest.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => RestoreAppAccessibility();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => RestoreAppAccessibility();
    }

    /// <summary>
    /// Turns on the Windows "screen reader present" flag while Onyx runs. Chrome, Edge, Electron apps and some others
    /// build their full UI Automation tree only when it is on. Does nothing when it was on already (a real screen reader),
    /// and then <see cref="RestoreAppAccessibility"/> leaves it on too. Program calls this once at start; any thread.
    /// </summary>
    public static void EnableAppAccessibility()
    {
        try
        {
            if (!SystemParametersInfoGet(SPI_GETSCREENREADER, 0, out var on, 0) || on != 0) return;
            if (Interlocked.CompareExchange(ref screenReaderOn, 1, 0) != 0) return;
            // SPIF_SENDCHANGE tells running apps through WM_SETTINGCHANGE, so open browsers switch too.
            if (!SystemParametersInfoSet(SPI_SETSCREENREADER, 1, 0, SPIF_SENDCHANGE))
            {
                Interlocked.Exchange(ref screenReaderOn, 0);
                Native.Log("screen reader flag", new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
            }
        }
        catch (Exception e) { Native.Log("screen reader flag", e); }
    }

    /// <summary>Puts the flag back if Onyx turned it on. Program calls this on exit; exit and crash handlers call it too. Safe to call twice.</summary>
    public static void RestoreAppAccessibility()
    {
        if (Interlocked.Exchange(ref screenReaderOn, 0) != 1) return;
        try { SystemParametersInfoSet(SPI_SETSCREENREADER, 0, 0, SPIF_SENDCHANGE); }
        catch (Exception e) { Native.Log("screen reader flag", e); }
    }

    private readonly record struct Info(ControlType Type, string Name, RectD Box, bool Enabled, bool Offscreen, string Help, bool Password, string Framework, string Aria, string Id, bool Editable);

    /// <summary>One element's properties: from the cache inside a cache scope, else live.</summary>
    private static Info? Read(AutomationElement el)
    {
        try
        {
            var p = el.Properties;
            var r = p.BoundingRectangle.ValueOrDefault;
            var type = p.ControlType.ValueOrDefault;
            return new Info(type, p.Name.ValueOrDefault ?? "", new RectD(r.X, r.Y, r.Width, r.Height),
                p.IsEnabled.ValueOrDefault, p.IsOffscreen.ValueOrDefault, p.HelpText.ValueOrDefault ?? "", p.IsPassword.ValueOrDefault,
                p.FrameworkId.ValueOrDefault ?? "", p.AriaRole.ValueOrDefault ?? "", p.AutomationId.ValueOrDefault ?? "",
                (type == ControlType.ComboBox || (type == ControlType.Group && p.IsKeyboardFocusable.ValueOrDefault)) && HoldsText(el));
        }
        catch (Exception e) { Failed("read", e); return null; }
    }

    /// <summary>
    /// A drop-down one types into, such as the search box of a web page. Not Value.IsReadOnly: that is false for plain Win32 drop-downs too.
    /// WPF and Win32 put a text box inside an editable one, and that box is on the list by itself.
    /// The same tells the editors of web pages that have no role, which are plain groups: a browser gives a group the keyboard and a text only
    /// when one can write in it.
    /// </summary>
    private static bool HoldsText(AutomationElement el) =>
        el.FrameworkAutomationElement.TryGetPropertyValue<bool>(el.Automation.PropertyLibrary.PatternAvailability.IsTextPatternAvailable, out var holds) && holds;

    /// <summary>UIA_E_TIMEOUT and TimeoutException share the HRESULT 0x80131505.</summary>
    private static bool Late(Exception e) => unchecked((uint)e.HResult) == 0x80131505 || e is TimeoutException;

    /// <summary>UIA_E_ELEMENTNOTAVAILABLE: the control went away while it was read. Pages do that all the time, and .NET names it after an event.</summary>
    private static bool Gone(Exception e) => unchecked((uint)e.HResult) == 0x80040201;

    private static void Failed(string what, Exception e)
    {
        failures++;
        if (Late(e)) timeouts++;
        if (Gone(e)) return;
        missing++;
        Native.Log(what, e);
    }

    private static bool TimedOut => timeouts >= MostTimeouts;

    /// <summary>
    /// Cleared if a window root ever has no cached children while a live read finds some. That would mean this Windows
    /// build does not cache children as documented, and every read then asks the app directly (slower, still right).
    /// </summary>
    internal volatile bool CachedKidsWork = true;

    private void CheckCachedKids(AutomationElement root, nint hwnd)
    {
        if (!CachedKidsWork) return;
        try
        {
            if (root.CachedChildren is { Length: > 0 }) return;
            // A window that is just being built had none a moment ago and has some now, so it is fetched once more.
            if (root.FindAllChildren(controls).Length > 0 && automation.FromHandle(hwnd).CachedChildren is not { Length: > 0 })
            {
                CachedKidsWork = false;
                Native.Log("cached children", new NotSupportedException("UI Automation did not cache children; reading live"));
            }
        }
        catch (Exception e) { Native.Log("cached children check", e); }
    }

    /// <summary>
    /// An element's control children. <paramref name="cached"/> says the element came with its children in the cache
    /// (from FromHandle or FindAll while the cache is on), so no call to the app is needed. The flag in the answer says
    /// the same for the children: true when they were fetched with the cache on.
    /// </summary>
    private (AutomationElement[] Kids, bool Cached) Kids(AutomationElement el, bool cached)
    {
        if (cached && CachedKidsWork)
        {
            try { if (el.CachedChildren is { } c) return (c, false); }
            catch (Exception e) { Native.Log("cached children", e); }
        }
        if (TimedOut) return (Array.Empty<AutomationElement>(), false);
        for (var again = true; ; again = false)
        {
            try { return (el.FindAllChildren(controls), CacheRequest.IsCachingActive); }
            // An app that is at work fails now and then, and has it a moment later.
            catch (Exception e) when (again && !Late(e) && !Gone(e)) { }
            catch (Exception e) { Failed("children", e); return (Array.Empty<AutomationElement>(), false); }
        }
    }

    private static bool Intersects(RectD a, RectD b) => a.MinX < b.MaxX && b.MinX < a.MaxX && a.MinY < b.MaxY && b.MinY < a.MaxY;
    private static bool Empty(RectD r) => r.Width <= 0 || r.Height <= 0;

    /// <summary>Web pages are a Document that holds the page's controls, not a text area.</summary>
    private static bool IsPage(Info i) => i.Framework is "Chrome" or "Gecko" || i.Aria is "document" or "application";

    private static string? Role(Info i, ControlType parent) => i.Type switch
    {
        ControlType.Button or ControlType.SplitButton => parent == ControlType.TitleBar || WindowButtons.Contains(i.Id) ? "window button" : "button",
        ControlType.CheckBox => "checkbox",
        ControlType.RadioButton => "radio",
        ControlType.Hyperlink => "link",
        ControlType.ComboBox => i.Password ? "password" : i.Editable ? "field" : "popup",
        ControlType.MenuItem => parent == ControlType.MenuBar ? "menu" : "menuitem",
        // The search role comes from the app or page's own role, never from a label. Safety relies on that.
        ControlType.Edit => i.Password ? "password" : i.Aria is "searchbox" ? "search" : "field",
        ControlType.Document => IsPage(i) ? null : i.Password ? "password" : "textarea",
        ControlType.Group => i.Editable ? "textarea" : null,
        ControlType.TabItem => "tab",
        ControlType.ListItem => "listitem",
        ControlType.DataItem => "row",
        ControlType.TreeItem => "treeitem",
        _ => null,
    };

    private static bool IsFieldRole(string role) => role is "field" or "textarea" or "search" or "password";

    /// <summary>Mac: title, description, then placeholder and help for fields. Never what is written inside a field.</summary>
    /// <param name="deep">False: name and help only, no calls to the app (the read is out of time).</param>
    private string Label(AutomationElement el, Info i, string role, bool kidsCached = false, bool deep = true)
    {
        var label = new[] { i.Name, i.Help }.Select(s => s.Trim()).FirstOrDefault(s => s.Length > 0) ?? "";
        if (label.Length == 0 && deep && !IsFieldRole(role))
        {
            var left = 8;
            label = TextInside(Kids(el, kidsCached), ref left);
        }
        return Native.Prefix(label, 120);
    }

    private readonly Editors editors = new();

    /// <summary>The control as the AI sees it.</summary>
    private Target Seen(AutomationElement el, Info i, string role, bool kidsCached = false, bool deep = true)
    {
        var target = new Target(role, Label(el, i, role, kidsCached, deep), Checked(el, role), i.Box);
        if (target.Label.Length > 0 || i is not { Type: ControlType.Group, Editable: true }) return target;
        var (page, id) = Key(el);
        var (name, hint) = editors.Name(page, id, deep || kidsCached ? Hint(el, kidsCached) : null);
        return target with { Label = Native.Prefix(name, 120), Hint = hint };
    }

    /// <summary>The last number of a runtime id is the element, and the ones before it are the page.</summary>
    private static (string Page, string Id) Key(AutomationElement el)
    {
        int[] id;
        try { id = el.Properties.RuntimeId.ValueOrDefault ?? Array.Empty<int>(); }
        catch (Exception e) { Failed("editor", e); id = Array.Empty<int>(); }
        return (string.Join('.', id.SkipLast(1)), string.Join("", id.TakeLast(1)));
    }

    /// <summary>
    /// The hint that stands in an editor. The browser draws it, so it is the one text in there that nobody can change. "": there is other text.
    /// Null: it has no parts, or they could not be read.
    /// </summary>
    private string? Hint(AutomationElement el, bool kidsCached = false)
    {
        using var scope = cache.Activate();
        var kids = Kids(el, kidsCached).Kids;
        if (kids.Length == 0) return null;
        var hint = "";
        foreach (var kid in kids)
        {
            var (text, type) = ((kid.Properties.Name.ValueOrDefault ?? "").Trim(), kid.Properties.ControlType.ValueOrDefault);
            if (text.Length == 0 && type == ControlType.Text) continue;
            // Nor can anybody change the name of a colleague that was picked from a list, and no hint begins like one.
            if (type != ControlType.Text || text[0] == '@' || kid.Properties.AriaProperties.ValueOrDefault?.Contains("readonly=true", StringComparison.Ordinal) != true) return "";
            hint += text;
        }
        return hint;
    }

    /// <summary>What is written in a box. Null when it does not tell.</summary>
    /// <param name="most">A longer text is read up to here.</param>
    public string? Written(AutomationElement el, int most)
    {
        // Some editors have no value and only a text.
        if (el.Patterns.Value.TryGetPattern(out var value)) return value.Value.ValueOrDefault;
        if (!el.Patterns.Text.TryGetPattern(out var text)) return null;
        var all = text.DocumentRange.GetText(most);
        if (el.Properties.ControlType.ValueOrDefault != ControlType.Group) return all;
        // An empty one reads as its hint, or as the mark for a thing that is no text.
        return Hint(el) is var hint && all.Trim() == (hint ?? "\uFFFC") ? "" : all;
    }

    private string TextInside((AutomationElement[] Kids, bool Cached) nodes, ref int left)
    {
        foreach (var node in nodes.Kids)
        {
            if (left-- <= 0 || TimedOut) break;
            if (Read(node) is not { } i || i.Type == ControlType.Edit || i.Password) continue;
            if (i.Name.Trim() is { Length: > 0 } s) return s;
            var deeper = TextInside(Kids(node, nodes.Cached), ref left);
            if (deeper.Length > 0) return deeper;
        }
        return "";
    }

    /// <summary>
    /// The check mark, or true for the selected tab or row, from the cache inside a cache scope (ToggleState and IsSelected are cached), else live.
    /// </summary>
    private bool? Checked(AutomationElement el, string role)
    {
        try
        {
            var f = el.FrameworkAutomationElement;
            // Not Patterns.Toggle.IsSupported: inside a cache scope it throws, because only the properties are cached.
            if (role == "checkbox" && f.TryGetPropertyValue<ToggleState>(toggleState, out var t))
                return t switch { ToggleState.On => true, ToggleState.Off => false, _ => null };
            if (role is "radio" or "tab" or "listitem" or "row" or "treeitem" && f.TryGetPropertyValue<bool>(isSelected, out var on)) return on || role == "radio" ? on : null;
        }
        catch (Exception e) { Failed("checked", e); }
        return null;
    }

    private AutomationElement? Root(nint hwnd)
    {
        try { return automation.FromHandle(hwnd); }
        catch (Exception e) { Failed("root", e); return null; }
    }

    /// <summary>
    /// The numbered control list, as the AI sees it. Open menus and drop-downs of the same app come first.
    /// One clock covers the walk and the labels: the walk keeps a little time for labels, and labels that need a look
    /// inside a control stop when the budget is spent (they keep their name and help).
    /// </summary>
    public Shot? Scan(Front front, int budgetMs = ScanBudgetMs)
    {
        var clock = Stopwatch.StartNew();
        timeouts = missing = 0;
        var found = new List<(AutomationElement El, Info Info, string Role, bool KidsCached)>();
        RectD frame;
        int index = 0, total;
        bool web = false, webReady = false, cut = false;
        List<Item> items;
        var walkMs = budgetMs * 85 / 100;
        using (cache.Activate())
        {
            if (Root(front.Hwnd) is not { } root || Read(root) is not { } top) return null;
            frame = Empty(top.Box) ? new RectD(-1e6, -1e6, 2e6, 2e6) : top.Box;
            CheckCachedKids(root, front.Hwnd);
            var queue = new List<(AutomationElement El, bool InWindow, ControlType Parent, bool IsRoot, bool KidsCached)>();
            foreach (var popup in front.Popups())
                if (Root(popup) is { } p) queue.Add((p, false, ControlType.Window, false, true));
            queue.Add((root, true, ControlType.Unknown, true, true));
            while (index < queue.Count && index < MostNodes && found.Count < MostItems && clock.ElapsedMilliseconds < walkMs && !TimedOut)
            {
                var (node, inWindow, parent, isRoot, kidsCached) = queue[index++];
                if ((isRoot ? top : Read(node)) is not { } info) continue;
                var box = info.Box;
                // Scrolled away or outside the window: skip it and everything in it. Menus may hang outside.
                if (inWindow && !isRoot && !Empty(box) && !Intersects(box, frame) && info.Type != ControlType.Menu) continue;
                if (info.Framework is "Chrome" or "Gecko") web = true;
                if (Role(info, parent) is { } role && box.Width > 2 && box.Height > 2 && info.Enabled && !info.Offscreen)
                    found.Add((node, info, role, kidsCached));
                // A browser tells a heading as text, and the title of a video is a link in one.
                if ((Leaves.Contains(info.Type) && info.Aria != "heading") || (info.Type == ControlType.Document && !IsPage(info))) continue;
                var kids = Kids(node, kidsCached);
                if (info.Type == ControlType.Document && IsPage(info))
                {
                    web = true;
                    if (kids.Kids.Length > 0) webReady = true;
                }
                var inside = inWindow && info.Type != ControlType.Menu;
                var shown = kids.Kids;
                // In a long list the rows that are scrolled away must not take the place of those that show.
                if (inside && shown.Length > MostKids) shown = shown.Where(k => Read(k) is { } i && (Empty(i.Box) || Intersects(i.Box, frame) || i.Type == ControlType.Menu)).ToArray();
                cut |= shown.Length > MostKids;
                foreach (var k in shown.Take(MostKids)) queue.Add((k, inside, info.Type, false, kids.Cached));
            }
            total = queue.Count;
            // Labels may need the text inside a control; check marks come from the cache. Both inside the same clock.
            List<Item> All() => found.Select(f => new Item(Seen(f.El, f.Info, f.Role, f.KidsCached, deep: clock.ElapsedMilliseconds < budgetMs && !TimedOut), f.El)).ToList();
            items = All();
            if (editors.Apart(items.Where(i => i.Target.Hint is not null).Select(i => Key(i.Element)))) items = All();
        }
        return new Shot(front, frame, items, index == total && !cut && missing == 0, clock.Elapsed.TotalMilliseconds) { Web = web, WebReady = webReady };
    }

    /// <summary>
    /// The control is one of this app: its process owns it, or it stands inside the app's window. The page that WhatsApp and others show in their
    /// window belongs to a process of its own (msedgewebview2.exe), and another app's window over it is never inside.
    /// </summary>
    private bool Within(AutomationElement el, Front front)
    {
        var pid = el.Properties.ProcessId.ValueOrDefault;
        if (pid == front.Pid || pid == front.AppPid) return true;
        if (front.Hwnd == 0) return false;
        var up = el;
        for (var n = 0; n < MostUp && up is not null; n++)
        {
            if (up.Properties.NativeWindowHandle.ValueOrDefault is var hwnd && hwnd != 0)
                return hwnd == front.Hwnd || Native.GetAncestor(hwnd, Native.GA_ROOT) == front.Hwnd;
            up = walker.GetParent(up);
        }
        return false;
    }
    /// <summary>A page can be deep, and each step up asks the other process.</summary>
    private const int MostUp = 60;

    /// <summary>The control that has the keyboard, when it belongs to this app.</summary>
    public (Target Target, AutomationElement Element)? Focus(Front front)
    {
        timeouts = 0;
        try
        {
            var el = automation.FocusedElement();
            if (el is null || Read(el) is not { } info) return null;
            if (!Within(el, front)) return null;
            var role = Role(info, ControlType.Unknown) ?? info.Type.ToString().ToLowerInvariant();
            var seen = Seen(el, info, role);
            return (Safety.Prompt(seen, front.Exe) && InTerminal(el) ? seen with { Label = "", Hint = null } : seen, el);
        }
        catch (Exception e) { Native.Log("focus", e); return null; }
    }

    private static readonly Regex TerminalPart = new(@"(?i)terminal|xterm|console", RegexOptions.CultureInvariant);
    /// <summary>A part of the page around this box calls itself a terminal. What cannot be read counts as one.</summary>
    private bool InTerminal(AutomationElement el)
    {
        try
        {
            // The page itself is named after its chat, which may well be about a terminal.
            for (var up = walker.GetParent(el); up is not null && up.Properties.ControlType.ValueOrDefault is not (ControlType.Document or ControlType.Window); up = walker.GetParent(up))
                if (TerminalPart.IsMatch($"{up.Properties.Name.ValueOrDefault} {up.Properties.AutomationId.ValueOrDefault} {up.Properties.ClassName.ValueOrDefault}")) return true;
            return false;
        }
        catch (Exception e) { Native.Log("terminal", e); return true; }
    }

    /// <summary>The same control read again, so a stale or renamed control never gets a click.</summary>
    public Target? Current(AutomationElement el)
    {
        timeouts = 0;
        if (Read(el) is not { } info) return null;
        var role = Role(info, ControlType.Unknown) ?? info.Type.ToString().ToLowerInvariant();
        return Seen(el, info, role);
    }

    /// <summary>What Windows knows about the control at a place. Null when nothing is there or it belongs to another app.</summary>
    public Target? Under(PointD at, Front front)
    {
        try
        {
            var found = automation.FromPoint(new System.Drawing.Point((int)Math.Round(at.X), (int)Math.Round(at.Y)));
            if (found is null) return null;
            return Within(found, front) ? Current(found) : null;
        }
        catch (Exception e) { Native.Log("under", e); return null; }
    }

    /// <summary>Inside: the control shows there, and a button of its own lies there.</summary>
    public enum Hit { Clear, Inside, Covered, OtherApp }

    /// <summary>What a real click at this point would hit.</summary>
    public Hit HitTest(AutomationElement el, PointD at, Front front)
    {
        try
        {
            var found = automation.FromPoint(new System.Drawing.Point((int)Math.Round(at.X), (int)Math.Round(at.Y)));
            if (found is null) return Hit.Covered;
            if (found.Properties.ProcessId.ValueOrDefault == self) return Hit.Covered;
            if (!Within(found, front)) return Hit.OtherApp;
            AutomationElement? walk = found;
            var inside = false;
            for (int n = 0; n < 12 && walk is not null; n++)
            {
                if (walk.Equals(el)) return inside ? Hit.Inside : Hit.Clear;
                inside |= Read(walk) is { } info && Role(info, ControlType.Unknown) is { } role && Engine.Clickable(role);
                walk = walker.GetParent(walk);
            }
            return Hit.Covered;
        }
        catch (Exception e) { Native.Log("hit", e); return Hit.Covered; }
    }

    /// <summary>
    /// Uses the control without the mouse: Toggle for check boxes, Invoke for buttons and links, then Select or Expand.
    /// Invoke can wait until a dialog it opened is closed, so it gets a short time and then counts as done.
    /// </summary>
    public bool Press(Item it)
    {
        var el = it.Element;
        try
        {
            if (it.Target.Role == "checkbox" && el.Patterns.Toggle.TryGetPattern(out var toggle)) return Done(toggle.Toggle);
            if (el.Patterns.Invoke.TryGetPattern(out var invoke)) return Done(invoke.Invoke);
            if (el.Patterns.SelectionItem.TryGetPattern(out var select)) return Done(select.Select);
            if (el.Patterns.ExpandCollapse.TryGetPattern(out var expand))
                return Done(expand.ExpandCollapseState.ValueOrDefault == ExpandCollapseState.Expanded ? expand.Collapse : expand.Expand);
            if (el.Patterns.Toggle.TryGetPattern(out var other)) return Done(other.Toggle);
        }
        catch (Exception e) { Native.Log("press", e); }
        return false;
    }

    /// <summary>
    /// The app has it as soon as it is asked. When only the answer is late, the app is still at work on it, and a second press would do it twice.
    /// </summary>
    private static bool Done(Action use)
    {
        var run = Task.Run(use);
        try { run.Wait(1500); }
        catch (AggregateException e) when (e.InnerException is { } late && Late(late)) { }
        return true;
    }

    /// <summary>
    /// Puts text into an empty native field in one go. Never on web pages and Electron apps: their scripts may not notice.
    /// Returns false to fall back to typing.
    /// </summary>
    public bool SetEmpty(AutomationElement el, string text)
    {
        try
        {
            if (Read(el) is not { } info || info.Type != ControlType.Edit || info.Password || IsPage(info) || info.Framework is "Chrome" or "Gecko" or "AccessKit" or "") return false;
            if (!el.Patterns.Value.TryGetPattern(out var value) || value.IsReadOnly.ValueOrDefault || (value.Value.ValueOrDefault ?? "").Length > 0) return false;
            value.SetValue(text);
            if (value.Value.ValueOrDefault == text) return true;
            value.SetValue("");
            return false;
        }
        catch (Exception e) { Native.Log("set value", e); return false; }
    }

    /// <summary>The class of that box. Other rich edit boxes take keys well, and a To field finds its people by them.</summary>
    internal string Garbles = "RichEditD2DPT";

    /// <summary>
    /// Puts text at the cursor of a rich edit box, in place of what is selected there. The Notepad of Windows 11
    /// loses and repeats letters that are sent as keys: "To: Subject: wwwwww". Windows carries this message to another program by itself.
    /// </summary>
    public bool Insert(AutomationElement el, string text)
    {
        try
        {
            var box = el.Properties.NativeWindowHandle.ValueOrDefault;
            if (box == 0 || !Native.ClassName(box).Contains(Garbles, StringComparison.OrdinalIgnoreCase) || Read(el) is not { Password: false }
                || (el.Patterns.Value.TryGetPattern(out var value) && value.IsReadOnly.ValueOrDefault)) return false;
            if (Native.SendMessageTimeoutW(box, 0x00C2 /* EM_REPLACESEL */, 1, text.ReplaceLineEndings("\r\n"), 0x2 /* SMTO_ABORTIFHUNG */, 3000, out _) == 0)
                throw new Miss("The app did not answer while the text went in. Read the box before you type again.");
            return true;
        }
        catch (Exception e) when (e is not Miss) { Native.Log("insert", e); return false; }
    }

    /// <summary>The cursor is in a search field that still holds an earlier search.</summary>
    public bool OldSearch(Front front)
    {
        if (Focus(front) is not { } f || f.Target.Role != "search") return false;
        try { return f.Element.Patterns.Value.TryGetPattern(out var v) && (v.Value.ValueOrDefault ?? "").Length > 0; }
        catch (Exception e) { Native.Log("old search", e); return false; }
    }

    /// <summary>Nodes and time the quick settle check may use.</summary>
    public const int CheckNodes = 400, CheckMs = 150;

    /// <summary>
    /// A quick check of what the window shows: one hash per control (type, name, visibility, field value, check mark) for up to 400 controls,
    /// breadth first like <see cref="Scan"/>, popups of the same app included. It changes when the content changes, and
    /// it is never stored or sent. Cheaper than a full read: a node cap of 400 instead of 3000, seven cached properties
    /// instead of seventeen, and no labels from inside controls or check marks. Null when the window could not be read.
    /// </summary>
    public Glance? Check(Front front)
    {
        var clock = Stopwatch.StartNew();
        timeouts = missing = 0;
        var nodes = new List<int>();
        int i = 0;
        var cut = false;
        var queue = new List<(AutomationElement El, bool Cached)>();
        using (light.Activate())
        {
            if (Root(front.Hwnd) is not { } root) return null;
            foreach (var popup in front.Popups()) if (Root(popup) is { } p) queue.Add((p, true));
            queue.Add((root, true));
            while (i < queue.Count && i < CheckNodes && clock.ElapsedMilliseconds < CheckMs && !TimedOut)
            {
                var (node, cached) = queue[i++];
                ControlType type;
                try
                {
                    var p = node.Properties;
                    type = p.ControlType.ValueOrDefault;
                    // Field text and check marks change without a new control. Password fields give no value.
                    var f = node.FrameworkAutomationElement;
                    var value = p.IsPassword.ValueOrDefault ? "" : f.TryGetPropertyValue<string>(valueId, out var v) ? v ?? "" : "";
                    var toggled = f.TryGetPropertyValue<ToggleState>(toggleState, out var t) ? (int)t : -1;
                    var selected = f.TryGetPropertyValue<bool>(isSelected, out var sel) && sel;
                    nodes.Add(HashCode.Combine((int)type, p.Name.ValueOrDefault ?? "", p.IsOffscreen.ValueOrDefault, value, toggled, selected));
                }
                catch (Exception e) { Failed("check", e); nodes.Add(0); continue; }
                if (Leaves.Contains(type)) continue;
                var kids = Kids(node, cached);
                cut |= kids.Kids.Length > CheckKids;
                foreach (var k in kids.Kids.Take(CheckKids)) queue.Add((k, kids.Cached));
            }
        }
        if (TimedOut || nodes.Count < 2) return null;
        // Whole only when the walk reached the end of the tree. Stopped by the clock or the node limit, a long list cut short, or a part that failed: only a prefix.
        var whole = i >= queue.Count && !cut && missing == 0;
        return new Glance(nodes, whole);
    }

    /// <summary>
    /// Where things are in the window: one hash per control. It changes when the page moves, and says nothing about the content. The clock or the size
    /// may cut it anywhere, so two of them are compared by <see cref="Settling.Steady"/>.
    /// </summary>
    /// <param name="at">What lies here is read first, so the part that scrolls is in it also when bars and menus fill the rest. Null: where the wheel turns.</param>
    public Glance? Layout(Front front, PointD? at = null)
    {
        var clock = Stopwatch.StartNew();
        using (cache.Activate())
        {
            if (Root(front.Hwnd) is not { } root || Read(root) is not { } top) return null;
            timeouts = 0;
            var (failed, cut) = (failures, false);
            var frame = Empty(top.Box) ? new RectD(-1e6, -1e6, 2e6, 2e6) : top.Box;
            // As Input.Aim does it.
            var first = at ?? (Input.Pointer is var pointer && frame.Contains(pointer) ? pointer : new PointD(frame.X + frame.Width / 2, frame.Y + frame.Height / 2));
            var queue = new List<(AutomationElement El, bool Cached)> { (root, true) };
            var nodes = new List<int>();
            int i = 0;
            while (i < queue.Count && nodes.Count < 500 && clock.ElapsedMilliseconds < 120 && !TimedOut)
            {
                var (node, cached) = queue[i++];
                var kids = Kids(node, cached);
                cut |= kids.Kids.Length > 60;
                var next = i;
                foreach (var kid in kids.Kids.Take(60))
                {
                    if (Read(kid) is not { } info) continue;
                    nodes.Add(HashCode.Combine((int)info.Box.X, (int)info.Box.Y));
                    // Of a part that does not show, where it is tells enough.
                    if (Leaves.Contains(info.Type) || (!Empty(info.Box) && !Intersects(info.Box, frame))) continue;
                    if (info.Box.Contains(first)) queue.Insert(next++, (kid, kids.Cached)); else queue.Add((kid, kids.Cached));
                }
            }
            return nodes.Count > 3 ? new Glance(nodes, i >= queue.Count && !cut && failures == failed) : null;
        }
    }

    /// <summary>The last line of a reading that is not complete, so nobody can say what is new on that page.</summary>
    public const string More = "(this page holds more than was read)";

    /// <summary>
    /// What the window says, in reading order, for a request that needs an answer. Never what is inside text fields.
    /// Documents with no parts of their own (Notepad, Word) give their visible text through the Text pattern.
    /// </summary>
    /// <param name="box">The message box of a chat. What stands above it is the chat, and that goes before the rest of a long page.</param>
    public List<string> Words(Front front, RectD? box = null)
    {
        var lines = new List<(string Text, RectD At)>();
        var documents = new List<(AutomationElement El, RectD At)>();
        var whole = false;
        // The same words said twice stand there twice, and a customer may answer with "5" or "?". Pictures of icons are neither letter nor digit.
        void Add(string s, RectD at, string around = "") { s = s.Trim(); if (s.Length > 0 && (s.Length > 1 || char.IsLetterOrDigit(s[0]) || s is "?" or "؟") && s != around) lines.Add((s, at)); }
        // True: all of it was read.
        bool Walk(AutomationElement root, RectD within)
        {
            var (clock, failed) = (Stopwatch.StartNew(), failures);
            // With the name of the element around it, which often says the same.
            var stack = new Stack<(AutomationElement El, bool Cached, string Around)>();
            stack.Push((root, true, ""));
            for (var count = 0; stack.Count > 0; )
            {
                if (count >= 2500 || clock.ElapsedMilliseconds >= ScanBudgetMs || TimedOut) return false;
                var (node, cached, around) = stack.Pop();
                if (Read(node) is not { } info || info.Password || info.Type is ControlType.Edit or ControlType.ComboBox or ControlType.Menu) continue;
                // A page of notes is an editor as well, and there the text is what the window says.
                if (info.Editable && info.Box.Height < within.Height / 2) continue;
                if (count > 0 && !Empty(info.Box) && !Intersects(info.Box, within)) continue;
                count++;
                var name = info.Name.Trim();
                Add(name, info.Box, around); Add(info.Help, info.Box, name);
                var kids = Kids(node, cached);
                if (kids.Kids.Length == 0 && info.Type == ControlType.Document && documents.Count < 2) documents.Add((node, info.Box));
                foreach (var k in kids.Kids.Reverse()) stack.Push((k, kids.Cached, name.Length > 0 ? name : around));
            }
            return failures == failed;
        }
        using (cache.Activate())
        {
            if (Root(front.Hwnd) is not { } root || Read(root) is not { } top) return new() { More };
            var frame = Empty(top.Box) ? new RectD(-1e6, -1e6, 2e6, 2e6) : top.Box;
            timeouts = 0;
            whole = Walk(root, frame);
            // Too much for one look, so the chat gets one of its own.
            if (!whole && box is { } b)
            {
                var first = lines.Where(l => Above(b, l.At)).ToList();
                lines.RemoveAll(l => Above(b, l.At));
                // What was slow may have stood beside the chat.
                timeouts = 0;
                whole = Walk(root, new RectD(b.X, frame.Y, b.Width, b.Y - frame.Y));
                // The app told even less this time.
                if (!whole && lines.Count(l => Above(b, l.At)) < first.Count) { lines.RemoveAll(l => Above(b, l.At)); lines.AddRange(first); }
            }
        }
        foreach (var (doc, at) in documents)
        {
            try
            {
                if (!doc.Patterns.Text.TryGetPattern(out var text)) continue;
                foreach (var range in text.GetVisibleRanges())
                    foreach (var line in (range.GetText(4000) ?? "").Split('\n')) Add(line, at);
            }
            catch (Exception e) { Native.Log("text", e); }
        }
        return Cut(lines, box, whole);
    }

    private static bool Above(RectD box, RectD at) => at.MinX < box.MaxX && box.MinX < at.MaxX && at.MinY < box.MinY;

    /// <summary>At most 90 different lines and 180 in all. A chat is taken from its end, where a new message stands, and any other page from its top.</summary>
    internal static List<string> Cut(IReadOnlyList<(string Text, RectD At)> lines, RectD? box, bool whole)
    {
        var (seen, taken) = (new HashSet<string>(), new SortedSet<int>());
        double Order(RectD at) => box is { } b && Above(b, at) ? -at.MaxY : double.MaxValue;
        foreach (var i in Enumerable.Range(0, lines.Count).OrderBy(i => Order(lines[i].At)))
            if (taken.Count < 180 && (seen.Contains(lines[i].Text) || (seen.Count < 90 && seen.Add(lines[i].Text)))) taken.Add(i);
        var kept = taken.Select(i => lines[i].Text).ToList();
        if (!whole || (box is null && taken.Count < lines.Count)) kept.Add(More);
        return kept;
    }
}
