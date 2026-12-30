using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Onyx.Core;

namespace Onyx.App;

/// <summary>The owner's choices, in %AppData%\Onyx\settings.json. No keys, and of what the owner said only the <see cref="Rules"/> and <see cref="Facts"/>, which they asked to have kept.</summary>
internal sealed partial class Settings
{
    /// <summary>The talk key: an id from <see cref="Desktop.TalkKeys"/>. Right Alt is AltGr on many layouts, so right Ctrl is the default.</summary>
    [JsonPropertyName("hotkey")] public string Hotkey { get; set; } = Desktop.DefaultTalkKey;
    /// <summary>The typed-box hotkey: an id from <see cref="Desktop.TypeCombos"/>.</summary>
    [JsonPropertyName("typeHotkey")] public string TypeHotkey { get; set; } = Desktop.TypeCombos[0].Id;
    /// <summary>The welcome window was closed with Done once.</summary>
    [JsonPropertyName("welcomed")] public bool Welcomed { get; set; }
    /// <summary>"base.en" or "small.en".</summary>
    [JsonPropertyName("speech")] public string Speech { get; set; } = "base.en";
    /// <summary>"parakeet", "whisper" or "cohere". Empty until the owner chooses one.</summary>
    [JsonPropertyName("engine")] public string Engine { get; set; } = "";
    /// <summary>The language Cohere expects: "en" (default), "ar" or "auto".</summary>
    [JsonPropertyName("speechLanguage")] public string SpeechLanguage { get; set; } = "en";
    [JsonIgnore] public SpeechEngine Preferred => Choose(Engine, SpeechSetup.Installed(SpeechEngine.Cohere));
    /// <summary>What the owner chose, else Cohere where it is installed: it mishears the least.</summary>
    internal static SpeechEngine Choose(string engine, bool cohere) => Enum.TryParse<SpeechEngine>(engine, true, out var e) ? e : cohere ? SpeechEngine.Cohere : SpeechEngine.Parakeet;
    /// <summary>The microphone's device id, or null for the Windows default.</summary>
    [JsonPropertyName("micDevice")] public string? MicDevice { get; set; }
    /// <summary>Which AI plans the requests. An API key is never in this file (<see cref="Secrets"/>).</summary>
    [JsonPropertyName("model")] public ModelChoice Model { get; set; } = new(ModelKind.Claude);
    /// <summary>Look at pictures: a request that has to see may get one picture at a time. On by default in this private build.</summary>
    [JsonPropertyName("pictures")] public bool Pictures { get; set; } = true;
    /// <summary>
    /// The file was saved by a version that knows pictures as a part of the work. An older one says "false" though the owner never chose it.
    /// </summary>
    [JsonPropertyName("picturesSet")] public bool PicturesSet { get; set; }
    /// <summary>The screen the dashboard was on last.</summary>
    [JsonPropertyName("display")] public string? Display { get; set; }
    /// <summary>Where the dashboard stands on each screen: x, y, how wide and how high, in units from the corner of its work area.</summary>
    [JsonPropertyName("places")] public Dictionary<string, double[]> Places { get; set; } = new();
    /// <summary>The microphone is closed in both modes until the owner takes it back.</summary>
    [JsonPropertyName("muted")] public bool Muted { get; set; }
    /// <summary>Open Mic: it hears everything. Off is Push to Talk: only while the talk key is held.</summary>
    [JsonPropertyName("openMic")] public bool OpenMic { get; set; }
    /// <summary>Once Onyx has learned the owner's voice (<see cref="OwnVoice"/>), nobody else is heard.</summary>
    [JsonPropertyName("onlyMe")] public bool OnlyMe { get; set; } = true;
    /// <summary>Questions, answers and failures are also spoken.</summary>
    [JsonPropertyName("speak")] public bool Speak { get; set; } = true;
    /// <summary>A large sphere says hello at every start.</summary>
    [JsonPropertyName("greets")] public bool Greets { get; set; } = true;
    /// <summary>In the open microphone only what begins with the name counts. Off: talk is enough while the room is quiet.</summary>
    [JsonPropertyName("wakeWord")] public bool WakeWord { get; set; }
    /// <summary>Onyx falls silent as soon as the owner speaks. Off: it finishes, and only "stop" ends it.</summary>
    [JsonPropertyName("talkOver")] public bool TalkOver { get; set; } = true;
    /// <summary>Once each morning Onyx says what day it is and what is planned, and the day it did that last.</summary>
    [JsonPropertyName("brief")] public bool Brief { get; set; }
    [JsonPropertyName("briefed")] public string Briefed { get; set; } = "";
    /// <summary>What stands in the middle of the dashboard: "sphere" or "reactor".</summary>
    [JsonPropertyName("hud")] public string Hud { get; set; } = "sphere";
    /// <summary>New notifications of Windows are told aloud: who and which app, never what they say (<see cref="App.Notices"/>).</summary>
    [JsonPropertyName("notices")] public bool Notices { get; set; } = true;
    /// <summary>The camera is on: Onyx knows the owner's face (<see cref="Sight"/>). Off until they switch it on.</summary>
    [JsonPropertyName("sight")] public bool Sight { get; set; }
    /// <summary>With the camera on, signs of the owner's hand count too.</summary>
    [JsonPropertyName("signs")] public bool Signs { get; set; } = true;
    /// <summary>The hand also moves the pointer, clicks, scrolls and switches the microphone's mode. Off until they switch it on: a hand at rest beside the face makes those signs too.</summary>
    [JsonPropertyName("handMouse")] public bool HandMouse { get; set; }
    /// <summary>Who speaks: an id from <see cref="HumanVoice.Voices"/>.</summary>
    [JsonPropertyName("voice")] public string Voice { get; set; } = HumanVoice.Default;
    /// <summary>Who speaks for Mega, the second AI.</summary>
    [JsonPropertyName("megaVoice")] public string MegaVoice { get; set; } = HumanVoice.Man;
    /// <summary>The voice that Mega really has: never that of Onyx.</summary>
    [JsonIgnore] public string Second => MegaVoice != Voice ? MegaVoice : HumanVoice.Voices.Select(v => v.Id).First(v => v != Voice);
    /// <summary>So long Onyx and Mega talk by themselves at most. Then they come to the point, and "go on" gives them as much again.</summary>
    [JsonPropertyName("talkMinutes")] public int TalkMinutes { get => talkMinutes; set => talkMinutes = Math.Clamp(value, 5, 240); }
    private int talkMinutes = 30;
    /// <summary>A test recording ends by itself after so many minutes, so a forgotten one does not go on all day. 0: only when the disk is nearly full.</summary>
    [JsonPropertyName("testMinutes")] public int TestMinutes { get => testMinutes; set => testMinutes = Math.Clamp(value, 0, 1440); }
    private int testMinutes = 60;
    /// <summary>Test recordings older than so many days are deleted when Onyx starts. 0, unless the owner chose otherwise: they stay until the owner deletes them.</summary>
    [JsonPropertyName("testDays")] public int TestDays { get => testDays; set => testDays = Math.Clamp(value, 0, 3650); }
    private int testDays;
    /// <summary>Names and words the owner uses, as they are spelled. Speech and the AI take them as spelling hints.</summary>
    [JsonPropertyName("words")] public IReadOnlyList<string> Words { get => Known.Names; set => Known.Load((value ?? new List<string>()).Select(w => Known.All.FirstOrDefault(n => string.Equals(n.Name, w?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? new KnownName(w ?? ""))); }
    /// <summary>What the file has about these names besides the spelling. After the words, which say what names there are.</summary>
    [JsonPropertyName("known")] public IReadOnlyList<KnownName> Details
    {
        get => Known.All.Where(n => n.Called.Count + n.Misheard.Count > 0).ToList();
        set { var had = (value ?? new List<KnownName>()).Where(n => n?.Name is not null).ToList(); Known.Load(Known.All.Select(n => had.Find(h => h.Name == n.Name) ?? n).Concat(had)); }
    }
    /// <summary>The same names with all that belongs to them. A change is saved by itself.</summary>
    [JsonIgnore] public Known Known { get; } = new();
    public Settings() => Known.Changed += Save;
    /// <summary>What the owner wants in every request: "never call a patient by name". The AI gets them each time, and they never allow a step (<see cref="Asked"/>).</summary>
    [JsonPropertyName("rules")] public List<string> Rules { get; set; } = new();
    /// <summary>What the owner asked to have remembered: "my car is parked at B2" (<see cref="Lasting"/>). Oldest first.</summary>
    [JsonPropertyName("facts")] public List<string> Facts { get; set; } = new();
    /// <summary>How Onyx talks to the owner: "calm", "witty" or "unhinged". A new one needs <see cref="App.Engine.ChangeBrains"/>.</summary>
    [JsonPropertyName("humour")] public string Humour { get; set; } = "unhinged";
    [JsonIgnore] public Humour Wit => Enum.TryParse<Humour>(Humour, true, out var h) && Enum.IsDefined(h) ? h : Core.Humour.Unhinged;
    /// <summary>"dark" or "light".</summary>
    [JsonPropertyName("theme")] public string Theme { get; set; } = "dark";
    /// <summary>The dictation key: an id from <see cref="Desktop.TalkKeys"/>, or none.</summary>
    [JsonPropertyName("dictateKey")] public string DictateKey { get; set; } = "";

    /// <summary>The owner's Taiba folder. Onyx only reads there. The one copy on disk is the snapshot in <see cref="Site"/>, which the owner has made.</summary>
    [JsonPropertyName("taiba")] public string Taiba { get; set; } = taiba;
    private static string taiba = @"F:\My Taiba";
    /// <summary>What the Taiba site lists, as tools/taiba/snapshot.py wrote it.</summary>
    public static string Site { get; private set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "OnyxTools", "taiba");

    /// <summary>The user's own folder, where files are looked for.</summary>
    public static string Home { get; private set; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    /// <summary>Documents\Onyx: the one folder where Mega reads and writes.</summary>
    public static string Shared => Path.Combine(Shelves[1], "Onyx");
    /// <summary>Where a file lies that the owner names to Mega: desktop, documents and downloads.</summary>
    public static string[] Shelves { get; private set; } = { Shelf(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Desktop"), Shelf(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Documents"), Shelf(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), "Downloads") };
    /// <summary>The folder that Windows names, or when it names none (it does so when that one is gone, as after OneDrive took over) the first that exists. Never empty: that would be the working directory.</summary>
    internal static string Shelf(string named, string name, string? home = null)
    {
        home ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var places = new[] { named, Path.Combine(home, "OneDrive", name), Path.Combine(home, name) }.Where(Path.IsPathFullyQualified).ToList();
        return places.Find(Directory.Exists) ?? places.LastOrDefault() ?? Path.Combine(Path.GetTempPath(), "Onyx", name);
    }

    public static string Folder { get; private set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Onyx");
    public static string LocalFolder { get; private set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Onyx");
    /// <summary>The headless checks keep their settings, logs and models apart from the owner's.</summary>
    public static void UseFolder(string root) { Home = root; Folder = Path.Combine(root, "roaming"); LocalFolder = Path.Combine(root, "local"); taiba = Path.Combine(root, "taiba"); Shelves = new[] { "Desktop", "Documents", "Downloads" }.Select(n => Path.Combine(root, n)).ToArray(); Site = Path.Combine(root, "site"); }
    private static string File => Path.Combine(Folder, "settings.json");
    /// <summary>The same once more, written after it. It is for a file that a power cut or a crash left empty or broken.</summary>
    private static string Twin => File + ".bak";
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>Why the last save did not reach the disk. Null: it did.</summary>
    [JsonIgnore] public string? Trouble { get; private set; }

    /// <summary>What the owner chose could not be read, and no copy of it is kept yet. So the next save makes one before it writes over it.</summary>
    private bool unread;

    public string HotkeyName => Desktop.Talk(Hotkey).Name;

    public static Settings Load()
    {
        if (!System.IO.File.Exists(File)) return new Settings();
        if (Read(File, out var broken) is { } s) return s;
        var second = Read(Twin, out _);
        if (second is not null) AppLog.Info("settings", "taken from the second file");
        s = second ?? new Settings();
        // The next save writes over it, and what the owner chose may still be read from it by hand.
        s.unread = (broken || second is null) && !Aside();
        return s;
    }

    /// <summary>Keeps what is there now beside it.</summary>
    private static bool Aside()
    {
        try { if (System.IO.File.Exists(File)) System.IO.File.Copy(File, File + ".damaged", true); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Native.Log("settings copy", e); return false; }
    }

    /// <summary>The words in a file. A backup or a virus scanner may hold it for a moment, so it tries for a second.</summary>
    private static string Text(string file)
    {
        for (var tries = 10; ; tries--)
            try { return System.IO.File.ReadAllText(file); }
            catch (Exception e) when (tries > 0 && e is IOException or UnauthorizedAccessException) { Thread.Sleep(100); }
    }

    /// <param name="broken">It could be read, and holds no settings.</param>
    private static Settings? Read(string file, out bool broken)
    {
        broken = false;
        try
        {
            if (!System.IO.File.Exists(file)) return null;
            var text = Text(file);
            broken = true;
            if (JsonSerializer.Deserialize<Settings>(text, Options) is { } s)
            {
                if (!Desktop.TalkKeys.Any(k => k.Id == s.Hotkey)) s.Hotkey = Desktop.DefaultTalkKey;
                if (!Desktop.TypeCombos.Any(c => c.Id == s.TypeHotkey)) s.TypeHotkey = Desktop.TypeCombos[0].Id;
                if (s.Engine is not ("parakeet" or "whisper" or "cohere")) s.Engine = "";
                s.SpeechLanguage = SpeechModels.Language(s.SpeechLanguage);
                if (s.Speech is not ("base.en" or "small.en")) s.Speech = "base.en";
                // Only the ChatGPT sign-in has no Windows version.
                if (s.Model is null || s.Model.Kind == ModelKind.ChatGpt) s.Model = new ModelChoice(ModelKind.Claude);
                s.Rules = Standing.Clean(s.Rules);
                s.Facts = Lasting.Clean(s.Facts);
                if (!HumanVoice.Voices.Any(v => v.Id == s.Voice)) s.Voice = HumanVoice.Default;
                if (!HumanVoice.Voices.Any(v => v.Id == s.MegaVoice)) s.MegaVoice = HumanVoice.Man;
                if (s.Theme is not ("dark" or "light")) s.Theme = "dark";
                if (s.DictateKey == s.Hotkey || !Desktop.TalkKeys.Any(k => k.Id == s.DictateKey)) s.DictateKey = "";
                if (!s.PicturesSet) { s.Pictures = true; s.Save(); }
                s.Notice();
                return s;
            }
        }
        catch (Exception e) { Native.Log("settings", e); }
        return null;
    }

    /// <summary>Why these words cannot be a rule, or null. Rules go to the AI with every request.</summary>
    public static string? Unfit(string rule) => Outgoing.Holds(rule) || Outgoing.Masked(rule) ? "There is a password or a code in that, so I don't keep it as a rule." : null;

    /// <summary>Keeps a lasting rule, in place of those it contradicts, and saves. False: it is there already, there is no room, or it is <see cref="Unfit"/>.</summary>
    public bool AddRule(string rule)
    {
        if (Unfit(rule) is not null) return false;
        var rules = Standing.Clean(Rules.Where(r => !Standing.Replaces(rule, r)).Append(rule));
        if (rules.SequenceEqual(Rules)) return false;
        Rules = rules;
        // One that rested is on now, and does not rest again when it is deleted.
        off.RemoveAll(r => string.Equals(r, rule, StringComparison.OrdinalIgnoreCase));
        Save();
        return true;
    }

    public void DropRule(string rule) { Rules = Rules.Where(r => r != rule).ToList(); Save(); }

    /// <summary>Keeps a fact, and saves. The oldest one goes when there are too many.</summary>
    public void AddFact(string fact) { Facts = Lasting.Clean(Facts.Append(fact)); Save(); }

    public void DropFact(string fact) { Facts = Facts.Where(f => f != fact).ToList(); Save(); }

    public void Save()
    {
        PicturesSet = true;
        Notice();
        try
        {
            Directory.CreateDirectory(Folder);
            if (unread && !Aside()) throw new IOException("what is there was never read");
            unread = false;
            var all = JsonSerializer.SerializeToUtf8Bytes(this, Options);
            Write(File, all);
            Trouble = null;
            // Now, and not before the next save: what the owner deleted is gone from both.
            try { Write(Twin, all); } catch (Exception e) { Native.Log("save settings twice", e); }
        }
        catch (Exception e)
        {
            Native.Log("save settings", e);
            Trouble = Disk.Full(e) ? "The disk is full, so the settings could not be saved." : "The settings could not be saved. Another program holds their file, or Windows protects it.";
        }
    }

    /// <summary>All of it or nothing: it is on the disk before it takes the place of the one before.</summary>
    private static void Write(string file, byte[] all)
    {
        var temp = File + ".tmp";
        using (var f = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(all); f.Flush(true); }
        System.IO.File.Move(temp, file, true);
    }
}
