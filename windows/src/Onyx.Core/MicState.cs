namespace Onyx.Core;

/// <summary>What the microphone does for the owner right now. The chosen mode (Push to Talk or Open Mic) is something else and never changes by itself.</summary>
public enum MicDoes { Ready, Listening, Hearing, Processing, Speaking, Muted, Paused, Reconnecting, Unavailable }

/// <summary>All that decides it, read at one moment.</summary>
public readonly record struct MicFacts
{
    public bool OpenMic { get; init; }
    public bool Muted { get; init; }
    /// <summary>Why nothing listens though nothing is broken: "the PC is locked". Null: it may listen.</summary>
    public string? Paused { get; init; }
    /// <summary>Buffers come from the microphone. Silence is buffers too, so this says that the stream works, not that somebody speaks.</summary>
    public bool Capturing { get; init; }
    /// <summary>It is closed on purpose until the talk key (<c>Mic.Resting</c>).</summary>
    public bool Resting { get; init; }
    /// <summary>What Windows said when the microphone did not open or broke off. Null: nothing.</summary>
    public string? Fault { get; init; }
    /// <summary>It is still being tried again.</summary>
    public bool Trying { get; init; }
    /// <summary>Why words cannot be read, for example a missing speech model.</summary>
    public string? Speech { get; init; }
    /// <summary>The talk key or the button is held.</summary>
    public bool Held { get; init; }
    /// <summary>Somebody speaks into it.</summary>
    public bool Voice { get; init; }
    public bool Works { get; init; }
    public bool Speaks { get; init; }
    /// <summary>The last words that were left alone, for a few seconds: why, and what helps.</summary>
    public (string Why, string Fix)? Ignored { get; init; }
    /// <summary>Another app records, so words without the name may be for a friend.</summary>
    public bool Call { get; init; }
    /// <summary>The owner wants to be heard only after the name, and it was not said.</summary>
    public bool Asleep { get; init; }
    /// <summary>Seconds of pure digital zeros. A muted headset sends them, and so does a noise gate while nobody speaks.</summary>
    public double Flat { get; init; }
    public string TalkKey { get; init; }
}

/// <summary>What the console, the tray and the test recorder say about the microphone, in one place so that all say the same.</summary>
/// <param name="Why">The reason, or a hint. Empty: none is needed.</param>
/// <param name="Live">Sound from the microphone arrives now. Only then may anything say that it is live.</param>
/// <param name="Retry">Only the owner can go on from here, by "Try again".</param>
public sealed record MicState(MicDoes Does, string Title, string Why, bool Live, bool Retry = false)
{
    public static MicState Of(MicFacts f)
    {
        var live = f.Capturing && !f.Muted && f.Paused is null;
        if (f.Muted) return new(MicDoes.Muted, "Muted", "The microphone is closed. Press Unmute to go on.", false);
        if (f.Paused is { } paused) return new(MicDoes.Paused, "Paused", paused, false);
        // With a Bluetooth headset the microphone opens only for the key.
        var resting = f.Resting && !f.Held && f.Fault is null;
        if (!f.Capturing && !resting)
            return f.Trying ? new(MicDoes.Reconnecting, "Reconnecting", f.Fault is { } wrong ? wrong + " Trying again." : "Opening the microphone.", false)
                : new(MicDoes.Unavailable, "Mic unavailable", f.Fault ?? "No sound comes from the microphone. Check that it is plugged in, then press Try again.", false, true);
        if (f.Speech is { } speech) return new(MicDoes.Paused, "Paused", speech, live);
        // The owner's own voice comes first: it is what they look for while they speak.
        if (f.Held) return f.Voice ? new(MicDoes.Hearing, "Hearing speech", "Let go to send.", live) : new(MicDoes.Listening, "Listening", "Speak, then let go to send.", live);
        if (f.Voice && f.OpenMic) return new(MicDoes.Hearing, "Hearing speech", "", live);
        if (f.Speaks) return new(MicDoes.Speaking, "Speaking", f.OpenMic ? "Say “stop” to interrupt." : "Press Interrupt or Esc to stop it.", live);
        if (f.Works) return new(MicDoes.Processing, "Processing", "", live);
        var why = f.Ignored is { } i ? $"{i.Why} {i.Fix}".Trim()
            : f.OpenMic && f.Call ? "Another app is using the microphone. Say “Onyx” first."
            : f.Flat > 10 ? "The microphone sends no sound at all. If you are speaking, check the mute button on it."
            : "";
        if (!f.OpenMic) return new(MicDoes.Ready, "Ready to hold", why.Length > 0 ? why : $"Hold {f.TalkKey} or the button and speak.", live);
        if (f.Asleep) return new(MicDoes.Listening, "Sleeping", why.Length > 0 ? why : "Say “Onyx” to wake me.", live);
        return new(MicDoes.Listening, "Listening", why.Length > 0 ? why : "Just talk.", live);
    }
}

/// <summary>Why a microphone did not open or broke off, in words that say what to do. Windows only gives a number.</summary>
public static class MicFault
{
    public const string None = "No microphone is connected. Plug one in, or turn on the headset.", Format = "This microphone sends a format that Onyx cannot read. Choose another one.";
    /// <param name="code">The HRESULT.</param>
    public static string Of(int code) => unchecked((uint)code) switch
    {
        0x80070005 => "Windows blocks it. Allow desktop apps under Windows Settings, Privacy, Microphone.",
        0x8889000A => "Another program has taken the microphone for itself. Close that program, or choose another microphone.",
        // Invalidated, resources invalidated, not found, gone.
        0x88890004 or 0x88890026 or 0x80070490 or 0x8007001F => "The microphone was disconnected.",
        0x88890010 => "The sound service of Windows is not running.",
        var other => $"The microphone did not open (error {other:X8}).",
    };
}
