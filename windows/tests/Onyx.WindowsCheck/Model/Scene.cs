using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using Onyx.App;
using Onyx.Core;
using Gdi = System.Drawing;

namespace Onyx.WindowsCheck;

/// <summary>
/// A made-up PC for the real AI: a <see cref="FakeDesk"/> whose windows react as the real apps do. Selecting, replacing and undoing
/// text, copying and pasting are here, what one app does is in <see cref="Screens"/>.
/// </summary>
internal sealed class Scene
{
    /// <summary>Installed on every made-up PC. The same names for every request, so the AI sessions can stay the same, as they do in the app.</summary>
    public static readonly string[] Installed =
    {
        "Calculator", "Calendar", "Camera", "Chrome", "Clock", "Discord", "Edge", "Excel", "File Explorer", "Find My Device", "Maps", "Microsoft Store", "Notepad", "OBS Studio",
        "OneNote", "Outlook", "Paint", "Phone Link", "Photos", "PowerPoint", "Settings", "Snipping Tool", "Spotify", "Steam", "Sticky Notes", "Task Manager", "Telegram",
        "Terminal", "VLC media player", "Visual Studio Code", "Voice Recorder", "Weather", "WhatsApp", "Word", "Zoom",
    };

    public FakeDesk Fake { get; }
    /// <summary>What the engine gets. It can only stand in front of a <see cref="FakeDesk"/>, so nothing here reaches this PC.</summary>
    public IDesk Desk { get; }
    /// <summary>The window a web address opens in.</summary>
    public FakeWindow Browser { get; }
    /// <summary>What a web address shows. Null: results of a search.</summary>
    public Func<string, Page?> Web { get; set; } = _ => null;
    /// <summary>Text of a window beyond its controls, as "read" gives it.</summary>
    public Dictionary<FakeWindow, List<string>> Text { get; } = new();
    /// <summary>What one app does: the verb, its object and the control that had the keyboard before.</summary>
    public Dictionary<FakeWindow, Action<string, string, Target?>> Acts { get; } = new();
    /// <summary>What a picture of a window shows right of its controls.</summary>
    public Dictionary<FakeWindow, Action<Gdi.Graphics>> Looks { get; } = new();
    /// <summary>What went out, in order: an app the <see cref="FakeDesk"/> does not know adds its own.</summary>
    public List<(string To, string Text)> Others { get; } = new();
    /// <summary>What is typed and not sent in each chat of <see cref="Screens.Respond"/>.</summary>
    public Dictionary<string, string> Drafts { get; } = new();
    /// <summary>The chats of <see cref="Screens.Respond"/> that were closed with the category Acknowledgement, in order.</summary>
    public List<string> Closed { get; } = new();
    /// <summary>Lines drawn or dragged with the button down.</summary>
    public List<List<PointD>> Strokes { get; } = new();
    /// <summary>Runs after every action, with its line in <see cref="FakeDesk.Did"/>.</summary>
    public Action<string>? Seen { get; set; }

    private readonly HashSet<int> open = new();
    private readonly Stack<(FakeWindow Window, string Box, string Text)> undo = new();
    private string clip = "", marked = "";
    private bool lent;
    private Target? keyboard;

    public Scene(params FakeWindow[] windows)
    {
        Browser = windows.FirstOrDefault(w => w.Name == "Chrome") ?? new FakeWindow("Chrome", "chrome.exe");
        var rest = Installed.Except(windows.Select(w => w.Name)).Select(n => n == "Chrome" ? Browser : new FakeWindow(n, n.Replace(" ", "") + ".exe", new Target("button", "New"), new Target("button", "Settings and more"), new Target("search", "Search " + n)));
        Fake = new FakeDesk(windows.Concat(rest).ToArray());
        foreach (var w in windows) open.Add(w.Id);
        keyboard = Fake.Now.Focus;
        Fake.On = React;
        Desk = DispatchProxy.Create<IDesk, Mirror>();
        ((Mirror)Desk).Scene = this;
    }

    public FakeWindow this[string app] => Fake.Apps[app];
    public IReadOnlyList<(string To, string Text)> Sent => Others.ToList();
    private int counted;

    public void Say(FakeWindow window, params string[] lines) => Text[window] = lines.ToList();

    public void Show(FakeWindow window, Page page)
    {
        window.Show(page.Shows.ToArray());
        window.Title = page.Title + (window == Browser ? " - Google Chrome" : "");
        window.Selected = null;
        window.Focus = page.Focus;
        Text[window] = page.Text.ToList();
    }

    private void React(string did)
    {
        var cut = did.IndexOf(' ');
        var (verb, what) = cut < 0 ? (did, "") : (did[..cut], did[(cut + 1)..]);
        if (verb == "open") open.Add(Fake.Now.Id);
        if (verb == "shell")
        {
            Fake.Now = Browser; open.Add(Browser.Id);
            Show(Browser, Web(what) ?? Screens.Other(what));
        }
        var now = Fake.Now;
        // Return in an empty box sends nothing.
        for (var sent = Fake.Sent; counted < sent.Count; counted++) if (sent[counted].Text.Trim().Length > 0) Others.Add(sent[counted]);
        if (verb == "type") Typed(now, what);
        else if (verb == "key") Key(now, what);
        else if (verb != "scroll") marked = "";
        if (Acts.TryGetValue(now, out var act)) act(verb, what, keyboard);
        keyboard = Fake.Now.Focus;
        Seen?.Invoke(did);
    }

    /// <summary>The <see cref="FakeDesk"/> put the text at the end. Marked text goes away, as in every text box.</summary>
    private void Typed(FakeWindow w, string text)
    {
        if (w.Focus is not { } box) return;
        var before = w.Typed.EndsWith(text, StringComparison.Ordinal) ? w.Typed[..^text.Length] : w.Typed;
        undo.Push((w, box.Label, before));
        if (w.Selected is { Length: > 0 } picked && before.Contains(picked)) { w.Typed = before.Replace(picked, text); w.Selected = null; }
        else w.Typed = Without(before) + text;
        marked = "";
    }

    private string Without(string text) => marked.Length > 0 && text.EndsWith(marked, StringComparison.Ordinal) ? text[..^marked.Length] : text;

    // shortcut: the caret is always at the end, so text is only marked from there back; add a place for it when a case needs words changed in the middle.
    private void Key(FakeWindow w, string keys)
    {
        if (w.Focus is null) return;
        var text = w.Typed;
        void Change(string to) { undo.Push((w, w.Focus!.Label, text)); w.Typed = to; marked = ""; }
        switch (keys)
        {
            case "ctrl+a": marked = text; break;
            case "ctrl+shift+left": marked = text[LastWord(Without(text))..]; break;
            case "shift+left": marked = text[Math.Max(0, Without(text).Length - 1)..]; break;
            case "shift+home": marked = text[(text.LastIndexOf('\n') + 1)..]; break;
            case "ctrl+c": clip = marked.Length > 0 ? marked : w.Selected ?? clip; break;
            case "ctrl+x": clip = marked.Length > 0 ? marked : w.Selected ?? clip; Change(Without(text)); break;
            case "ctrl+v" when !lent: Change(Without(text) + clip); break;
            case "delete" or "forwarddelete" when marked.Length > 0: Change(Without(text)); break;
            case "delete" when text.Length > 0: Change(text[..^1]); break;
            case "ctrl+delete": Change(text[..LastWord(text)]); break;
            case "return" when w.Focus.Role == "textarea": Change(Without(text) + "\n"); break;
            case "ctrl+z" when undo.TryPop(out var last): last.Window.Holds[last.Box] = last.Text; marked = ""; break;
            default: marked = ""; break;
        }
    }

    private static int LastWord(string text) => text.TrimEnd().LastIndexOf(' ') + 1;

    private byte[] Picture(FakeWindow w)
    {
        using var image = new Gdi.Bitmap(1200, 900);
        using (var g = Gdi.Graphics.FromImage(image))
        {
            g.Clear(Gdi.Color.WhiteSmoke);
            using var font = new Gdi.Font("Segoe UI", 12);
            g.DrawString(w.Title, font, Gdi.Brushes.Black, 20, 20);
            foreach (var item in w.Items().Where(i => i.Target.Rect.MaxY < 900))
            {
                var r = item.Target.Rect;
                var box = new Gdi.RectangleF((float)r.X, (float)r.Y, (float)r.Width, (float)r.Height);
                g.FillRectangle(Gdi.Brushes.LightGray, box);
                g.DrawString(item.Target.Label, font, Gdi.Brushes.Black, box);
            }
            if (Looks.TryGetValue(w, out var look)) look(g);
            using var pen = new Gdi.Pen(Gdi.Color.Black, 5);
            foreach (var s in Strokes.Where(s => s.Count > 1)) g.DrawLines(pen, s.Select(p => new Gdi.PointF((float)p.X, (float)p.Y)).ToArray());
        }
        using var file = new MemoryStream();
        image.Save(file, Gdi.Imaging.ImageFormat.Jpeg);
        return file.ToArray();
    }

    /// <summary>
    /// Passes everything on to the <see cref="FakeDesk"/> and changes a few answers. A proxy, because <see cref="IDesk"/> grows on other
    /// branches: this file stays as it is there.
    /// </summary>
    public class Mirror : DispatchProxy
    {
        internal Scene Scene = null!;

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            args ??= Array.Empty<object?>();
            if (method!.Name is "Lend" or "GiveBack") Scene.lent = method.Name == "Lend";
            if (args is [PointD at, ..] && method.Name == "Down") Scene.Strokes.Add(new() { at });
            if (args is [PointD to] && method.Name == "Move" && Scene.Strokes.LastOrDefault() is { } stroke && Scene.held) stroke.Add(to);
            if (method.Name is "Down" or "Up") Scene.held = method.Name == "Down";
            var answer = method.Invoke(Scene.Fake, BindingFlags.DoNotWrapExceptions, null, args, null);
            return method.Name switch
            {
                "LoadApps" => Task.FromResult<IReadOnlyList<string>>(Installed),
                // A window that nobody opened yet is only an installed app.
                "Windows" or "OpenWindows" => ((IReadOnlyList<Place>)answer!).Where(p => Scene.open.Contains(p.Id)).ToList(),
                "Words" => Scene.Fake.Apps.Values.First(w => w.Front.Equals(args[0])) is var w && Scene.Text.TryGetValue(w, out var more) ? ((List<string>)answer!).Concat(more).ToList() : answer,
                "Picture" => new Glimpse(Scene.Picture(Scene.Fake.Now), 1200, 900, new RectD(0, 0, 1200, 900), (bool)args[1]!),
                "Find" when answer is null && Near((string)args[0]!) is { } name => method.Invoke(Scene.Fake, new object[] { name }),
                _ => answer,
            };
        }

        /// <summary>"VS Code" and "VLC" find their app too. The real search is Apps.Find, which is not what is tested here.</summary>
        private static string? Near(string spoken) => Installed.FirstOrDefault(n => Regex.IsMatch(n, $@"(?i)\b{Regex.Escape(spoken)}\b")) ?? (Regex.IsMatch(spoken, "(?i)^(vs ?code|google chrome|microsoft (edge|word|excel|outlook|paint))$")
            ? Installed.First(n => spoken.EndsWith(n.Split(' ')[^1], StringComparison.OrdinalIgnoreCase)) : null);
    }
    private bool held;
}

/// <summary>What a window shows after a click or a web address.</summary>
internal sealed record Page(string Title, IReadOnlyList<Target> Shows, IReadOnlyList<string> Text, Target? Focus = null);
