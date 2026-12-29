using Onyx.Core;

namespace Onyx.App;

/// <summary>What the microphone does, said in one place: the two modes, mute, the hold button and "Try again".</summary>
internal sealed partial class Main
{
    /// <summary>The names of the two modes, the same everywhere.</summary>
    public static string Mode(bool openMic) => openMic ? "Open Mic" : "Push to Talk";

    /// <summary>What the console, the tray and the test recorder show.</summary>
    public MicState Microphone { get; private set; } = new(MicDoes.Reconnecting, "Reconnecting", "", false);
    /// <summary>The microphone that is really open, and whether it stands in for the chosen one.</summary>
    public (string? Name, bool Instead) MicInUse => (mic.Device, mic.Instead);
    /// <summary>How loud the microphone is now, 0 to 1, also before anything decides whether to listen.</summary>
    public double Level => Microphone.Live ? mic.Level : 0;

    private bool reads;

    private MicState Now() => MicState.Of(new MicFacts
    {
        OpenMic = Settings.OpenMic, Muted = Settings.Muted, Paused = locked ? "The PC is locked." : asleep ? "The PC was asleep." : previewing ? "A test recording is playing." : null,
        Capturing = hands is { Capturing: true }, Resting = mic.Resting, Fault = mic.Fault, Trying = hands is { Trying: true },
        Speech = lesson is not null ? "Learning your voice. Read the lines aloud." : hands?.Why, Held = micOn || talkShown, Voice = hands is { Hearing: true },
        Works = Engine.Running || reads, Speaks = Speaking.Now || Engine.TheyTalk, Ignored = hands?.Ignored, Call = other is { Now.Call: true }, Asleep = hands is { Asleep: true }, Flat = mic.Flat, TalkKey = Settings.HotkeyName,
    });

    /// <summary>Tells everybody when it changed. It costs nothing when it did not.</summary>
    private void Watchful()
    {
        Gaps();
        if (Engine is null || Now() is var now && now == Microphone) return;
        Microphone = now;
        if (Trail.On) Trail.Note("microphone", new { state = now.Title, why = now.Why, live = now.Live, device = mic.Device, instead = mic.Instead });
        deck?.Refresh();
        pages?.Refresh();
    }

    /// <summary>Mute closes the microphone itself, so Windows shows it as free. It is no mode, and it stays until the owner takes it back.</summary>
    public void SetMuted(bool on, string by = "the console")
    {
        if (Settings.Muted == on) return;
        AppLog.Info("mic", $"{(on ? "muted" : "not muted")}, by {by}");
        Settings.Muted = on;
        if (on) Unhold();
        Attend();
        if (Trail.On) Trail.Note(on ? "muted" : "unmuted", new { by });
        Save();
        Watchful();
        Tells(on ? "Microphone muted" : "Microphone open again");
    }

    /// <summary>What was being said is dropped: nobody may act on words from before a mute.</summary>
    private void Unhold()
    {
        var spoke = talkShown;
        CancelTalk();
        (talkShown, holder) = (false, null);
        mic.Abort();
        if (spoke) Engine.EndListening(null);
    }

    /// <summary>The owner pressed "Try again".</summary>
    public void RetryMic() { AppLog.Info("mic", "opened again by the owner"); hands?.Retry(); Watchful(); }

    // ---- one hold at a time, from the key or from the button ------------------------------------------------------

    /// <summary>"key" or "button" while it is down. The other one does nothing meanwhile, so that one hold is one request.</summary>
    private string? holder;
    private int holds;

    private void Press(string by, bool dictate = false)
    {
        if (holder is not null) return;
        holder = by; holds++;
        if (Trail.On) Trail.Note("hold began", new { id = $"K{holds}", by, dictate, muted = Settings.Muted });
        TalkDown(dictate);
        Watchful();
    }

    private void LetGo(string by, bool alone)
    {
        if (holder != by) return;
        holder = null;
        if (Trail.On) Trail.Note("hold ended", new { id = $"K{holds}", by });
        _ = TalkUp(alone);
        Watchful();
    }

    /// <summary>The button of the console.</summary>
    /// <param name="cancelled">The pointer was taken away without being let go, or the window lost the keyboard: nothing of it counts.</param>
    public void Hold(bool down, bool cancelled = false)
    {
        if (down) Press("button");
        else if (!cancelled) LetGo("button", true);
        else if (holder == "button") { if (Trail.On) Trail.Note("hold cancelled", new { id = $"K{holds}" }); Unhold(); Watchful(); }
    }
}
