using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Onyx.Core;

namespace Onyx.App;

/// <summary>"Record test session": it begins only when the owner presses the button, each time, and every file of it stays in one folder on this PC.</summary>
internal sealed partial class Main
{
    /// <summary>The session that is open now. Null: nothing is recorded.</summary>
    public TestSession? Test { get; private set; }
    /// <summary>Why the last one could not begin or ended by itself. Null: nothing went wrong.</summary>
    public string? TestTrouble { get; private set; }
    /// <summary>Beside the logs, where neither OneDrive nor another account of this PC reads.</summary>
    public static string TestsFolder => Path.Combine(Settings.LocalFolder, "test-recordings");
    /// <summary>The version and which source it was made from.</summary>
    public static string Build => typeof(Main).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? typeof(Main).Assembly.GetName().Version?.ToString() ?? "unknown";

    /// <param name="between">The owner agrees that Push to Talk is recorded between the holds too.</param>
    public bool StartTest(bool between)
    {
        if (Test is not null || Engine is null) return false;
        if (previewing) { TestTrouble = "A test recording is playing. Stop it first."; Redraw(); return false; }
        (TestTrouble, Marked) = (null, 0);
        try
        {
            Private(TestsFolder);
            var now = DateTimeOffset.Now;
            var id = now.ToString("yyyy-MM-dd_HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture);
            Test = new(Path.Combine(TestsFolder, id), new(id, now, Build, between));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or PlatformNotSupportedException)
        {
            Native.Log("test session", e);
            TestTrouble = e is IOException ? e.Message : "Windows did not let Onyx make the folder for recordings.";
            Redraw();
            return false;
        }
        var mine = Test;
        // A session that is over must not wait in memory for its longest time to pass.
        var saved = new CancellationTokenSource();
        _ = mine.Done.ContinueWith(_ => saved.Cancel(), TaskScheduler.Default);
        if (Settings.TestMinutes is > 0 and var most) _ = Task.Delay(most * MinuteMs, saved.Token).ContinueWith(_ => ui.BeginInvoke(() =>
        {
            if (Test != mine) return;
            _ = StopTest("the longest time that you allow");
            TestTrouble = $"The recording ended by itself after {most} minutes and is saved. How long one may be is under Settings, Recordings.";
            Redraw();
        }), default, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
        mine.Failed += () => ui.BeginInvoke(() => { if (Test == mine) { TestTrouble = mine.Trouble; Ends(); } });
        mic.Sound += Records; Trail.Told += Records; Trail.Sound += Records; Engine.Told += Records;
        AppLog.Info("test session", "recording");
        mine.Event("setup", new { mode = Mode(Settings.OpenMic), muted = Settings.Muted, device = mic.Device, stand_in = mic.Instead, only_my_voice = Settings.OnlyMe, talk_key = Settings.HotkeyName, windows = Environment.OSVersion.Version.ToString() });
        mic.Needed = Needs;
        if (Private() is { } stopped) mine.Pause(stopped);
        Gaps();
        Badges();
        Redraw();
        return true;
    }

    /// <summary>A minute of <see cref="Settings.TestMinutes"/>. A check makes it short.</summary>
    internal static int MinuteMs = 60_000;

    /// <summary>Deletes the recordings that are older than the owner chose, and none when they chose nothing. Returns how many.</summary>
    internal int OldTests()
    {
        if (Settings.TestDays <= 0) return 0;
        var gone = 0;
        foreach (var r in TestRecording.All(TestsFolder).Where(r => r.Info.Started < DateTimeOffset.Now.AddDays(-Settings.TestDays) && !Unfinished.Contains(r.Info.Id)))
            try { r.Delete(); gone++; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Native.Log("old recording", e); }
        if (gone > 0) AppLog.Info("test session", $"{gone} deleted, older than {Settings.TestDays} days");
        return gone;
    }

    /// <summary>Stops at once and saves.</summary>
    public Task StopTest(string reason = "you pressed Stop and save")
    {
        if (Test is not { } t) return Task.CompletedTask;
        var saved = t.Stop(reason);
        TestTrouble = t.Trouble;
        Ends();
        return saved;
    }

    private void Ends()
    {
        mic.Sound -= Records; Trail.Told -= Records; Trail.Sound -= Records;
        if (Engine is not null) Engine.Told -= Records;
        if (Test is { } t)
        {
            writing.Add(t.Info.Id);
            _ = t.Done.ContinueWith(_ => ui.BeginInvoke(() => { writing.Remove(t.Info.Id); Redraw(); }), TaskScheduler.Default);
        }
        Test = null;
        mic.Needed = Needs;
        Badges();
        AppLog.Info("test session", TestTrouble is null ? "saved" : "ended by itself");
        Redraw();
    }

    /// <summary>The sessions whose files are not whole yet: the one that is recorded, and one that was just stopped.</summary>
    public IEnumerable<string> Unfinished => Test is { } t ? writing.Append(t.Info.Id) : writing;
    private readonly List<string> writing = new();

    /// <summary>Marks a missed command from any app.</summary>
    private const int MissedHotkey = 2;
    private Badge? badge;
    /// <summary>The owner always sees that it records: on the dashboard, on the tray icon, and in the corner of the screen while the dashboard is away.</summary>
    private void Badges()
    {
        tray?.Records(Test is not null);
        var wanted = Test is not null && (deck is null || deck.WindowState == System.Windows.WindowState.Minimized);
        if (wanted == (badge is not null)) return;
        if (wanted) (badge = new(this)).Show(); else { badge!.Close(); badge = null; }
    }

    /// <summary>It stands still, and the reason for it is gone.</summary>
    public bool CanResume => Test is { Paused: not null } && Private() is null;

    /// <summary>The owner listens to a recording. The microphone is closed meanwhile, or Onyx would take what it hears for a request.</summary>
    public bool Previewing { get => previewing; set { if (value == previewing) return; previewing = value; if (value) Unhold(); Attend(); } }
    private bool previewing;

    /// <summary>After a mute, a lock or a lost permission the recording goes on only when the owner says so.</summary>
    public void ResumeTest()
    {
        if (Test is not { } t || Private() is not null) return;
        t.Resume();
        Gaps();
        Redraw();
    }

    /// <summary>What became of everything that was said lately, in numbers and reasons. It is always on; a recording is not.</summary>
    private readonly Attempts attempts = new();

    /// <summary>
    /// The owner said something, and nothing came of it. It says at which step it was lost, and keeps the facts for whoever looks into it: beside the
    /// log, and in the recording when there is one.
    /// </summary>
    public void MarkMissed()
    {
        if (Engine is null) return;
        var now = Now();
        var mark = attempts.Mark(new(Settings.OpenMic, now.Live, now.Title, now.Why, Settings.HotkeyName, hands?.Least ?? Attempts.Speech), Stopwatch.GetTimestamp());
        LastMissed = (DateTime.Now, mark.Says);
        AppLog.Row("missed", mark.Row.Prepend(new("at", DateTimeOffset.Now)).ToDictionary(p => p.Key, p => p.Value));
        AppLog.Info("missed command", $"marked, lost at {mark.Where.ToString().ToLowerInvariant()}");
        // While a recording stands still nothing is written into it.
        if (Test is { Paused: null } t) { t.Event("missed command", new { mode = Mode(Settings.OpenMic), microphone = now.Title, why = now.Why, lost_at = mark.Where.ToString().ToLowerInvariant(), says = mark.Says }); Marked++; }
        // On the pill, unless it is in use, and always on the page. It is not spoken: the voice would talk into the next try.
        if (!Engine.Running && !Engine.Listening) Engine.Finish(mark.Says, longer: true);
        Redraw();
    }

    /// <summary>The last mark and what it came to. Null: there was none since Onyx started.</summary>
    public (DateTime At, string Says)? LastMissed { get; private set; }

    /// <summary>A line for each attempt that is over, so that they can be counted: attempts.jsonl beside the log. No words are in it.</summary>
    private void Count(bool all = false) { foreach (var row in attempts.Finished(Stopwatch.GetTimestamp(), all)) AppLog.Row("attempts", row); }
    /// <summary>How many of them there are in this session.</summary>
    public int Marked { get; private set; }

    public void OpenTests()
    {
        try { Private(TestsFolder); Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { TestsFolder }, UseShellExecute = false }); }
        catch (Exception e) { Native.Log("open recordings", e); }
    }

    /// <summary>What must not be recorded now. Null: nothing.</summary>
    private string? Private() => Settings.Muted ? "you muted the microphone" : locked ? "the PC was locked" : asleep ? "the PC went to sleep" : mic.Denied ? "Windows took back the permission for the microphone" : null;

    /// <summary>Is told of everything that may have changed that.</summary>
    private void Gaps()
    {
        if (Test is not { } t) return;
        if (t.Paused is null && Private() is { } stopped) { t.Pause(stopped); Redraw(); }
        t.MicGap(!t.Info.Between && !Settings.OpenMic && holder is null && !mic.Taking ? "between two holds, left out as you chose"
            : mic.Resting ? "the headset microphone is closed until you hold the key"
            : hands is { Capturing: false } ? mic.Fault ?? "no sound arrived from the microphone" : null);
    }

    /// <summary>Something needs the microphone though no key is held.</summary>
    private bool Needs => OpenMicStatus is not null || lesson is not null || Test is { Info.Between: true, Paused: null };

    // From the threads of the sound card and of the player: they only hand it over.
    private void Records(float[] sound, int rate, long ticks) =>
        Test?.Hear(Track.Mic, Array.ConvertAll(sound, s => (short)Math.Clamp(s * 32767f, short.MinValue, short.MaxValue)), rate, ticks - (long)(sound.Length * (double)Stopwatch.Frequency / rate));
    private void Records(bool mega, ReadOnlySpan<short> sound, int rate, long ticks) => Test?.Hear(mega ? Track.Mega : Track.Onyx, sound.ToArray(), rate, ticks);
    private void Records(string what, object? facts, long ticks) => Test?.Event(what, facts, ticks);
    private void Records(Tell kind, string text) => Test?.Event("answer", new { kind = kind.ToString().ToLowerInvariant(), words = text });

    /// <summary>Only the owner's account of Windows, and Windows itself, may open the folder.</summary>
    private static void Private(string folder)
    {
        var own = new DirectorySecurity();
        own.SetAccessRuleProtection(true, false);
        foreach (var who in new[] { WindowsIdentity.GetCurrent().User!, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) })
            own.AddAccessRule(new(who, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        var d = new DirectoryInfo(folder);
        if (d.Exists) d.SetAccessControl(own); else { Directory.CreateDirectory(Path.GetDirectoryName(folder)!); d.Create(own); }
    }
}
