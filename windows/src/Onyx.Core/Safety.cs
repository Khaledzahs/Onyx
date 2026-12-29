using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>There is no "ask the owner" here. A step runs, or it is left out, or it is refused.</summary>
public abstract record Verdict
{
    public sealed record Allow : Verdict;
    /// <summary>Cannot be taken back, so it runs only when the owner's words ask for it (<see cref="Asked.For"/>). Else it is left out.</summary>
    /// <param name="What">What the step would do, for the AI: "press Return, which sends it".</param>
    /// <param name="ByName">A yes to it counts only with the name or the talk key.</param>
    public sealed record Needs(Act Act, string What, bool ByName = false) : Verdict;
    public sealed record Deny(string Text) : Verdict;
}

/// <summary>
/// Every step from every lane passes here right before it runs.
/// Rules follow Freefall's gate.py (MIT), with label checks added.
/// On Windows the "bundle" argument is the process executable name, such as WindowsTerminal.exe.
/// </summary>
public static partial class Safety
{
    private const RegexOptions O = RegexOptions.CultureInvariant;

    /// <summary>Names of buttons that do something that cannot be taken back, by what the owner must have asked for. The first match counts.</summary>
    private static readonly (Act Act, Regex Names)[] Risky =
    {
        (Act.Unsaved, new(@"(?i)^\W*(don['’]?t save|discard( (all|my|the|unsaved))*( changes)?|(close|exit|quit|leave) without saving)\W*$", O)),
        (Act.Remove, new(@"(?i)\b(delete|remove|erase|trash|discard|don['’]?t save|uninstall|reset|format|overwrite|replace|clear all)\b", O)),
        (Act.Pay, new(@"(?i)\b(pay|buy|purchase|order|checkout|check out|subscribe|transfer|withdraw|donate)\b", O)),
        (Act.Send, new(@"(?i)\b(send|submit|post|publish|tweet|share|invite)\b", O)),
        (Act.Grant, new(@"(?i)\b(authorize|allow|grant|install)\b", O)),
        (Act.Power, new(@"(?i)\b(sign out|log out|shut down|restart)\b", O)),
        (Act.Change, new(@"(?i)\b(unsubscribe|deploy|merge)\b", O)),
        (Act.Agree, new(@"(?i)\b(confirm|approve|accept|agree)\b", O)),
    };

    private static Verdict? Button(string label, string bundle, string role = "")
    {
        foreach (var (act, names) in Risky) if (names.IsMatch(label)) return new Verdict.Needs(act, $"click “{Shown(Core.Text.Prefix(label, 60))}”");
        if (Other(label, role is "row" or "listitem" or "treeitem") is { } more) return more;
        return RunsCode(bundle) && Runs.IsMatch(label) ? new Verdict.Needs(Act.Code, $"click “{Shown(Core.Text.Prefix(label, 60))}”") : null;
    }

    /// <summary>Programs whose text fields are mostly messages, and browsers, where the field's name decides.</summary>
    private static readonly Regex MessageApps = new(@"(?i)(discord|whatsapp|telegram|signal|slack|teams|messenger|skype|viber|wechat|outlook|olk\.exe|thunderbird|hxoutlook|instagram|snapchat|phoneexperiencehost)", O);
    private static readonly Regex Canvas = new(@"(?i)^(mspaint|paintdotnet|krita|gimp(-[\d.]+)?|photoshop)(\.exe)?$", O);
    private static readonly Regex WebApps = new(@"(?i)^(chrome|msedge|brave|firefox|opera|vivaldi|arc|comet)\.exe$", O);
    /// <summary>The app that chats run in. In a browser it is the site, and one that nobody knows counts for this page only.</summary>
    public static string App(string bundle, string title) => (!WebApps.IsMatch(bundle) ? bundle : InboxPage.IsMatch(title) ? "respond.io" : MessageApps.Match(title) is { Success: true } site ? site.Value : title).ToLowerInvariant().Replace(".exe", "");

    /// <summary>A window to write to people in, an app or a page.</summary>
    public static bool Chats(string bundle, string title) => App(bundle, title) is var app && (app == "respond.io" || MessageApps.IsMatch(app));
    private static readonly Regex CallName = new(@"(?i)^\W*((start|make|place)\s+)?(an?\s+)?((voice|video|audio|phone)\s+)?call(?!\s*(s\b|back|end|ed|history|log|settings|info))(\W|$)|^\W*(بدء\s+)?(ال)?(اتصال|مكالمة|اتصل)", O);
    /// <summary>The button of a chat app that calls the one whose chat is open: "Start Voice Call", "Video call", "اتصال".</summary>
    public static bool Calls(Target t, string bundle, string title) => t.Role is "button" or "link" or "menuitem" && MessageApps.IsMatch(App(bundle, title)) && CallName.IsMatch(t.Label);
    private static readonly Regex MessageFields = new(@"(?i)\b(messages?|reply|replies|comments?|chat|post|tweet|caption|write to|send|what'?s happening|what'?s on your mind|for snippets)\b|رساله|رسالة|تعليق|اكتب", O);

    /// <summary>
    /// A field where Return can send what is in it. A search box, an address line and a file name never count. In a message app
    /// every other field does; on a web page the field's name decides, and a field without a name counts, to be safe. So does every other
    /// field on a page of respond.io.
    /// </summary>
    /// <param name="title">The title of the window, for a browser.</param>
    public static bool Message(Target? field, string bundle, string title = "")
    {
        if (field is null || !field.IsField || field.Role == "search") return false;
        var k = Router.Key(field.Says);
        if (new[] { "to", "cc", "bcc", "from", "subject", "search", "find", "address", "quick switcher", "where would you like to go" }.Any(x => k == x || k.StartsWith(x + " ", StringComparison.Ordinal)) || Letter(k)) return false;
        if (MessageFields.IsMatch(field.Says)) return true;
        return MessageApps.IsMatch(bundle) || (k.Length == 0 && WebApps.IsMatch(bundle)) || InboxPage.IsMatch(title) || Prompt(field, bundle);
    }

    // ---- respond.io --------------------------------------------------------------------------------------------

    /// <summary>"(5) Maiz - Test Clinic - Inbox - respond.io - Google Chrome". Edge adds "and 3 more pages". A search for the name has nothing before it.</summary>
    private static readonly Regex InboxPage = new(@"(?i)\s[-–—|]\s+respond\.io(?=$|\s[-–—|]\s|\sand\s\d)", O);
    /// <summary>"Use @ to mention a teammate. Comments are only visible to your team."</summary>
    private static readonly Regex TeamBox = new(@"(?i)\b(comments?|to mention|internal)\b", O);

    /// <summary>The box for comments to the team on respond.io. What is written there never reaches the customer.</summary>
    /// <param name="title">The title of the window.</param>
    public static bool Internal(Target? field, string title) => field is { IsField: true } && InboxPage.IsMatch(title) && TeamBox.IsMatch(field.Says);

    /// <summary>The message boxes of a window. A browser shows boxes of its own around a page of respond.io, and only those of the page are editors without a name.</summary>
    /// <param name="title">The title of the window.</param>
    public static List<Target> Boxes(IEnumerable<Target> shown, string bundle, string title)
    {
        var all = shown.Where(t => Message(t, bundle, title)).ToList();
        return InboxPage.IsMatch(title) && all.Exists(t => t.Hint is not null) ? all.FindAll(t => t.Hint is not null) : all;
    }

    /// <summary>The buttons beside a chat. The filters "Closed", "Unassigned", "Snoozed" and "Blocked Contacts" only show other chats.</summary>
    private static readonly (Act Act, Regex Names)[] InboxButtons =
    {
        (Act.Close, new(@"(?i)^\W*(close\b(?! (tab|window|dialog|popup|panel|menu|search|preview|sidebar|banner)\b)|reopen\b)", O)),
        (Act.Assign, new(@"(?i)^\W*((re|un)?assign(ee)?\b|take ?over\b)", O)),
        (Act.Snooze, new(@"(?i)^\W*(un)?snooze\b", O)),
        (Act.Block, new(@"(?i)^\W*(un)?block\b", O)),
        // They start a workflow, which can write to the customer.
        (Act.Change, new(@"(?i)^\W*shortcuts?\b", O)),
        // WhatsApp charges for each one.
        (Act.Template, new(@"(?i)\btemplates?\b", O)),
    };
    private static readonly Dictionary<string, (Act Act, string What)> InboxKeys = new()
    {
        ["ctrl+q"] = (Act.Close, "closes the chat"), ["ctrl+shift+q"] = (Act.Close, "opens the chat again"), ["ctrl+m"] = (Act.Assign, "assigns the chat"),
        ["ctrl+u"] = (Act.Snooze, "snoozes the chat"), ["ctrl+s"] = (Act.Change, "starts a workflow"),
    };

    /// <summary>
    /// What a step on a page of respond.io does beyond <see cref="Check"/>, and null when nothing or on any other page: a chat is closed,
    /// assigned, snoozed or blocked and a template sent only when the owner's words ask for it. Return sends from every box there but the search.
    /// </summary>
    /// <param name="title">The title of the window.</param>
    public static Verdict.Needs? Inbox(Step step, Target? target, Target? focus, string title)
    {
        if (!InboxPage.IsMatch(title)) return null;
        if (step is Step.Key k)
        {
            if (InboxKeys.TryGetValue(Combo(k.Keys), out var does)) return new(does.Act, $"press {Combo(k.Keys)}, which {does.What}");
            return k.Keys[^1] == "return" && (focus?.IsField != true || Message(focus, "", title)) ? new(Act.Send, $"press {Combo(k.Keys)}, which sends") : null;
        }
        var (tap, names) = step switch
        {
            Step.Click c => (c.With, new[] { target?.Label ?? c.Label }),
            Step.Point p => (p.With, new[] { p.Name, target?.Label ?? "" }),
            _ => (null, Array.Empty<string>()),
        };
        // A chat can be with "Block 5 Store". The X of the window has its own role.
        if (tap?.Button == "right" || (target is { } on && (on.IsField || SendCheck.IsRow(on.Role) || on.Role == "window button"))) return null;
        foreach (var (act, risky) in InboxButtons)
            if (names.FirstOrDefault(risky.IsMatch) is { } name) return new(act, $"click “{Shown(Core.Text.Prefix(name, 60))}”");
        return null;
    }

    private static string Combo(IReadOnlyList<string> keys) => string.Join("+", Keys.Modifiers.Where(keys.Contains).Concat(keys.Where(x => !Keys.Modifiers.Contains(x))));

    // Mac original: the first line below (rm -rf, sudo, mkfs, dd, fork bomb, curl or wget piped to a shell, the Mac disk tools).
    // The second line adds PowerShell and cmd patterns for Windows.
    private static readonly Regex Shell = new(
        @"(?i)(rm\s+-[a-z]*r[a-z]*f|rm\s+-[a-z]*f[a-z]*r|\bsudo\b|\bmkfs\b|\bdd\s+if=|:\(\)\s*\{|curl[^|]*\|\s*(ba|z)?sh|wget[^|]*\|\s*(ba|z)?sh|\bdiskutil\s+erase|csrutil\s+disable" +
        @"|\biex\b|invoke-expression|(invoke-webrequest|iwr)[^|]*\|\s*iex|remove-item\b[^\n]*-recurse|\brd\s+/s|\brmdir\s+/s|\bdel\s+(/[a-z]\s+)*/[sq]\b|\bformat\s+[a-z]:|\breg\s+delete|set-executionpolicy|\bbcdedit|\bvssadmin\s+delete|\bcipher\s+/w" +
        @"|\b(ri|rm|del|erase|rmdir|rd|remove-item)\s[^\n]*\s-r(ecurse)?\b|\bicm\b|invoke-command|scriptblock\]?::create|start-process\b[^\n]*-verb\s+runas" +
        @"|\bdiskpart\b|\bmshta\b|-encodedcommand\b|\s-enc?\s|downloadstring|frombase64string|\bcertutil\b[^\n]*-urlcache|\bbitsadmin\b" +
        // Disks, accounts, scheduled tasks, ownership, the registry and loading code into system hosts.
        @"|\bformat-volume\b|\bclear-disk\b|\bremove-partition\b|\bshutdown(\.exe)?\b[^\n]*\s[/-][srpf]\b|\bnet(\.exe)?\s+(user|localgroup)\b|\bschtasks(\.exe)?\b[^\n]*[/-]create\b" +
        @"|\bwmic\b|\btakeown\b|\bicacls\b|\breg(\.exe)?\s+(add|import|load|restore)\b|\brundll32\b|\bregsvr32\b)", O);

    private static readonly Regex Runs = new(@"(?i)\b(run|execute|debug|paste|play|start|launch|continue)\b", O);

    // Mac original: bundle IDs (com.apple.dt., iterm, raycast, xcode, automator, shortcuts, keyboardmaestro...). Windows matches executable names.
    /// <summary>Apps where typed or pasted text can run as code. Matched broadly: a wrong match only means the owner has to name the app.</summary>
    private static readonly Regex CodeApps = new(
        @"(?i)(windowsterminal|\bwt\.exe|cmd\.exe|powershell|pwsh|\bwsl|bash|conhost|mintty|wezterm|alacritty|hyper|tabby|warp|kitty|ghostty|" +
        @"\bpythonw?\b|\bpy\.exe|\bnode\.exe|\bssh\.exe|diskpart|cscript|wscript|mshta|\bruby|\birb\b|perl|\bphp|sqlcmd|\bpsql|\bmysql|" +
        @"\bcode\b|vscode|vscodium|cursor|windsurf|devenv|rider|idea|pycharm|webstorm|sublime_text|notepad\+\+|\bzed\b|" +
        @"claude|chatgpt|codex|autohotkey|powertoys|powerautomate|pad\.console|taskscheduler|taskschd|regedit|\bmmc\b|jupyter|rstudio|docker|" +
        // Start and Windows search: typed words plus Return run a program, like the Run box.
        @"searchhost|searchapp|searchui|startmenuexperiencehost)", O);

    private static readonly Regex GuardedApps = new(
        @"(?i)\b(terminal|command prompt|powershell|windows powershell|cmd|registry editor|task scheduler|credential manager|disk management|computer management|group policy|local group policy|services|warp|wezterm|alacritty|hyper|mintty|console|script editor|autohotkey)", O);

    private static readonly Regex PasswordApps = new(@"(?i)(1password|agilebits|bitwarden|keepassxc|keepass|dashlane|lastpass|enpass|nordpass|proton ?pass|roboform|keeper|credential manager|credentialuibroker)", O);

    /// <summary>Apps that hold passwords. A picture of one is never taken.</summary>
    public static bool IsPasswordApp(string nameOrExe) => PasswordApps.IsMatch(nameOrExe);

    /// <summary>Typed text reaches a shell in these apps, so they get keys only when the owner's words point there (<see cref="MeantCode"/>).</summary>
    public static bool RunsCode(string bundle) => bundle.Length == 0 || CodeApps.IsMatch(bundle);

    /// <summary>Characters that cannot be shown truthfully: line breaks, controls, invisible and text-direction marks.</summary>
    private static bool Hidden(Rune c) => Rune.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator
        or UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse or UnicodeCategory.Surrogate or UnicodeCategory.OtherNotAssigned;

    private static string Shown(string text)
    {
        var sb = new StringBuilder();
        foreach (var r in text.EnumerateRunes()) sb.Append(Hidden(r) ? "·" : r.ToString());
        return sb.ToString();
    }

    private static readonly HashSet<string> General = new() { "windows", "editor", "microsoft", "visual", "studio", "desktop", "management", "manager", "local", "computer", "preview" };

    /// <summary>
    /// <paramref name="app"/> and <paramref name="bundle"/> describe what was found; bundle is null for a folder. Any ordinary app
    /// opens. A terminal, a code app, the registry and the like open only when the owner named them.
    /// </summary>
    public static Verdict CheckOpen(string app, string? bundle, string? alias, IReadOnlyList<string> words)
    {
        // A Store app has no program name here, so its own name decides.
        if (!GuardedApps.IsMatch(app) && (bundle is null || !CodeApps.IsMatch(bundle.Length > 0 ? bundle : app))) return new Verdict.Allow();
        return Named(app, words, alias) ? new Verdict.Allow() : new Verdict.Needs(Act.Name, $"open {Shown(app)}");
    }

    /// <summary>The owner's words name this app. "Terminal" names Windows Terminal and "registry" the Registry Editor. The general words in a name do not.</summary>
    public static bool Named(string app, IReadOnlyList<string> words, string? alias = null)
    {
        var names = Core.Text.Split(Router.Key(app), ' ').Where(w => w.Length > 3 && !General.Contains(w)).Append(Router.Key(app)).Append(Router.Key(alias ?? "")).Where(n => n.Length > 0).ToList();
        return words.Any(request => names.Any(n => (" " + Router.Key(request) + " ").Contains(" " + n + " ", StringComparison.Ordinal)) || Misspelt(request, names));
    }

    /// <summary>One of these names is in the request as speech recognition writes it, in Arabic letters or as another word: "افتح كلود واكتب مرحبا" and "open cloud" name Claude.</summary>
    // shortcut: "cloud" is the only English one that was heard; add the next one here, not by sound, or "good" would name Visual Studio Code.
    private static bool Misspelt(string request, IReadOnlyCollection<string> names)
    {
        var said = Core.Text.Split(Router.Key(request), ' ');
        var spoken = names.Select(n => KeyValuePair.Create(n, true)).ToList();
        bool Fits(string run) => (run == "cloud" && names.Contains("claude")) || Names.Pick(run, spoken) is { Whole: true } || (Names.English(run) is { } own && names.Contains(own));
        // "و" is "and", and is written as part of the next word.
        return Enumerable.Range(0, said.Count).SelectMany(i => Enumerable.Range(1, Math.Min(4, said.Count - i)).Select(n => string.Join(" ", said.Skip(i).Take(n))))
            .Any(run => Fits(run) || (run.StartsWith('و') && Fits(run[1..])));
    }

    /// <summary>Going to an open window. Words that point at one window count as naming it, since the AI works out which one that is.</summary>
    public static Verdict CheckWindow(string app, string bundle, IReadOnlyList<string> words) =>
        words.Any(Place.Pointed) ? new Verdict.Allow() : CheckOpen(app, bundle, null, words);

    /// <summary>
    /// Text on a screen must not be able to pick an address. The owner said it exactly, or asked to go to its name: "open example" for example.com.
    /// Other words never count, and only .com is guessed. Null means not said, false means only the name was said.
    /// </summary>
    public static bool? SaidAddress(string site, string request)
    {
        static string Bare(string w) => w.StartsWith("www.", StringComparison.Ordinal) ? w[4..] : w;
        site = Bare(site.ToLowerInvariant());
        var edge = ".,!?;:\"'()“”‘’".ToCharArray();
        var words = request.ToLowerInvariant().Replace(" dot ", ".").Split((char[]?)null).Select(w => Bare(w.Trim(edge))).Where(w => w.Length > 0).ToList();
        if (words.Contains(site)) return true;
        // "The respond chats" names the site, "respond to Sara" does not.
        if (Sites.Name(site) == "respond") return Asked.SiteRespond(request) ? false : null;
        var parts = site.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || parts[1] != "com") return null;
        for (int start = 1; start < words.Count; start++)
        {
            if (!new[] { "open", "visit", "to", "launch" }.Contains(words[start - 1])) continue;
            var joined = "";
            foreach (var w in words.Skip(start).Take(4)) { joined += w; if (joined == parts[0]) return false; }
        }
        return null;
    }

    /// <summary>Code apps get keys only when the owner's words or the app in front at the start point there.</summary>
    public static bool MeantCode(string app, string bundle, string? start, string request)
    {
        if (bundle == start) return true;
        var said = new HashSet<string>(Core.Text.Split(Router.Key(request), ' '));
        // Mac original: terminal, shell, command, code, script. powershell and cmd are added for Windows.
        var names = Core.Text.Split(Router.Key(app), ' ').Where(w => Core.Text.Count(w) > 2).ToList();
        return said.Overlaps(new[] { "terminal", "shell", "command", "code", "script", "powershell", "cmd" }) || names.Any(said.Contains) || Misspelt(request, names);
    }

    /// <summary>
    /// A web address can carry text off this PC. The AI may word a search itself, but a long stretch the owner did not say, or a
    /// long number or code, could be text from the screen: that search is left out.
    /// </summary>
    public static Verdict CheckWeb(string site, string query, IReadOnlyList<string> words)
    {
        if (site.Contains('.') && !words.Any(w => SaidAddress(site, w) is not null)) return new Verdict.Deny("I only open addresses you say.");
        var said = words.SelectMany(w => Core.Text.Split(Router.Key(w.ToLowerInvariant().Replace(" dot ", ".")), ' ')).ToHashSet();
        var own = Core.Text.Split(Router.Key(query), ' ').Where(w => !said.Contains(w)).ToList();
        if (own.Count > 8 || own.Any(w => w.Length > 24 || w.Count(char.IsDigit) > 5)) return new Verdict.Needs(Act.Search, $"search {site} for “{Shown(Core.Text.Prefix(query, 60))}”");
        return new Verdict.Allow();
    }

    private static readonly Regex Recipients = new(@"^(to|cc|bcc|recipients?|add (people|recipients?)|(type|enter|start typing) (a )?name|الي|نسخه|(ال)?مستلم)", O);
    private static readonly Regex Address = new(@"(?<who>[^\s<>()\[\],;:""']+)@[^\s<>()\[\],;:""'@]+\.[^\s<>()\[\],;:""'@.]{2,}", O), Letters = new(@"\p{L}{2,}|\d{3,}", O);

    /// <summary>
    /// The full addresses in <paramref name="text"/>, typed as the people of an email, whose part before the @ fits no name the owner said.
    /// Text on the screen could have chosen them.
    /// </summary>
    public static IReadOnlyList<string> Strangers(string text, string label, IReadOnlyList<string> words)
    {
        if (!Recipients.IsMatch(Core.Text.Fold(Router.Key(label)))) return Array.Empty<string>();
        var names = words.SelectMany(Asked.People).SelectMany(n => Letters.Matches(n)).Select(m => m.Value).ToList();
        // "saraahmed92@" holds Sara and Ahmed.
        bool Holds(string run) => names.Any(n => Sees.Alike(n, run) || Enumerable.Range(3, Math.Max(0, run.Length - 3)).Any(k => Sees.Alike(n, run[..k]) || Sees.Alike(n, run[^k..])));
        return Address.Matches(text).Where(m => !Letters.Matches(m.Groups["who"].Value).Any(r => Holds(r.Value))).Select(m => m.Value).ToList();
    }

    /// <summary>Keys that reach a shell in one step. Always refused; the open step starts apps instead.</summary>
    private static readonly Dictionary<string, string> Shut = new()
    {
        ["win+r"] = "I never open the Run box. Ask me to open the app instead.",
        ["win+x"] = "I never open the power user menu. It reaches the terminal.",
    };

    private static readonly Dictionary<string, (Act Act, string What)> Doors = new()
    {
        ["ctrl+alt+delete"] = (Act.Power, "open the security screen"),
        ["ctrl+shift+escape"] = (Act.Name, "open Task Manager"),
        ["win+l"] = (Act.Power, "lock the PC"),
    };

    /// <summary>Keys that only move around, copy or change the view. They are safe in a code app too.</summary>
    private static readonly HashSet<string> SafeCombos = new()
    {
        "ctrl+l", "ctrl+t", "ctrl+f", "ctrl+c", "ctrl+a", "ctrl+z", "ctrl+y", "ctrl+shift+z", "ctrl+s", "ctrl+n", "ctrl+[", "ctrl+]", "ctrl+=", "ctrl+-",
        "ctrl+tab", "ctrl+shift+tab", "shift+tab", "alt+tab",
    };
    private static readonly HashSet<string> SafeKeys = new() { "up", "down", "left", "right", "tab", "escape", "pageup", "pagedown", "home", "end",
        "volumeup", "volumedown", "volumemute", "nexttrack", "previoustrack", "playpause" };

    /// <summary><paramref name="focus"/> is the field that has the keyboard, when known.</summary>
    public static Verdict Check(Step step, Target? target, Target? focus, string bundle)
    {
        switch (step)
        {
            case Step.Click { With: { } tap }: return CheckTap(tap, target?.Label ?? "", bundle);
            case Step.Point { With: { } tap } p: return CheckTap(tap, $"{p.Name}\n{target?.Label}", bundle);
            case Step.Drag d: return CheckDrag(d.What, target?.Label ?? "", Array.Empty<string>());
            case Step.Fill f: return CheckFill(f.Text, focus, bundle, Array.Empty<string>());
            // That only puts the cursor there. The box of Phone Link is called "Send a message".
            case Step.Click when target?.IsField == true: return new Verdict.Allow();
            case Step.Click: return target is null ? new Verdict.Deny("That control is gone.") : Button(target.Label, bundle, target.Role) ?? new Verdict.Allow();
            // The AI chose the name from a picture, so what Windows knows about that place counts as well.
            case Step.Point p: return Button(p.Name, bundle) ?? Button(target?.Label ?? "", bundle, target?.Role ?? "") ?? new Verdict.Allow();
            case Step.Type t:
            {
                if ((target ?? focus)?.Role == "password") return new Verdict.Deny("I never type into password fields.");
                var plain = Regex.Replace(t.Text, @"\$\{?IFS\}?", " ", O);
                plain = Regex.Replace(plain, @"[\\'""`]", "", O);
                plain = plain.Replace("^", ""); // cmd escapes such as r^m^d^i^r
                if (Shell.IsMatch(plain)) return new Verdict.Deny("That text is a dangerous shell command.");
                if (RunsCode(bundle) && !(Prompt(target ?? focus, bundle) && Draft(t.Text)))
                {
                    if (Core.Text.Count(t.Text) > 300) return new Verdict.Deny("That is too much text to check for this app.");
                    if (t.Text.EnumerateRunes().Any(Hidden)) return new Verdict.Deny("I only type one plain line at a time in this app.");
                    return new Verdict.Needs(Act.Code, "type here, where text can run as a command");
                }
                // The line breaks of a message go in as Shift+Return, which sends nothing. But a tab can move on to the Send button, and there the next one presses it.
                if (t.Text.SkipWhile(c => c != '\t').Any(Core.Text.IsNewline) && !MailApps.IsMatch(bundle) && Message(focus ?? target, bundle)) return new Verdict.Needs(Act.Send, "type a tab and then a new line, which can press Send here");
                return new Verdict.Allow();
            }
            case Step.Key k:
            {
                var keys = k.Keys;
                var combo = Combo(keys);
                if (Shut.TryGetValue(combo, out var shut)) return new Verdict.Deny(shut);
                if (Doors.TryGetValue(combo, out var door)) return new Verdict.Needs(door.Act, door.What);
                if (combo == "ctrl+v" && focus?.Role == "password") return new Verdict.Deny("I never type into password fields.");
                if (SafeCombos.Contains(combo) || keys.All(SafeKeys.Contains)) return new Verdict.Allow();
                if (Prompt(focus, bundle) && combo is "delete" or "forwarddelete" or "return" or "ctrl+return") return keys[^1] == "return" ? new Verdict.Needs(Act.Send, $"press {combo}, which sends") : new Verdict.Allow();
                if (RunsCode(bundle)) return new Verdict.Needs(Act.Code, $"press {combo} here, where it can run something");
                if (keys[^1] == "return" && (Message(focus, bundle) || (keys.Count > 1 && MessageApps.IsMatch(bundle)) || (keys.Contains("ctrl") && focus?.IsField == true && WebApps.IsMatch(bundle)))) return new Verdict.Needs(Act.Send, $"press {combo}, which sends");
                if (combo == "alt+s" && MessageApps.IsMatch(bundle)) return new Verdict.Needs(Act.Send, "press alt+s, which sends");
                // Outside a text field these delete the selected file, mail or row. On a canvas Ctrl+Z brings it back.
                if (!Canvas.IsMatch(bundle) && keys[^1] is "delete" or "forwarddelete" && focus?.IsField != true) return new Verdict.Needs(Act.Remove, $"press {combo}, which can delete what is selected");
                return new Verdict.Allow();
            }
            case Step.Open o: return CheckOpen(o.Name, "", null, Array.Empty<string>());
            case Step.Web w: return CheckWeb(w.Site, w.Query, Array.Empty<string>());
            default: return new Verdict.Allow();
        }
    }
}
