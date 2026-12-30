namespace Onyx.Core.Tests;

public class MicStateTests
{
    private static readonly MicFacts Good = new() { Capturing = true, TalkKey = "right Ctrl" };

    [Fact]
    public void TheModeIsNotTheState()
    {
        Assert.Equal("Ready to hold", MicState.Of(Good).Title);
        Assert.Contains("right Ctrl", MicState.Of(Good).Why);
        Assert.Equal("Listening", MicState.Of(Good with { OpenMic = true }).Title);
        Assert.Equal("Listening", MicState.Of(Good with { Held = true }).Title);
    }

    public static TheoryData<MicFacts, MicDoes> Table => new()
    {
        // What stops it comes before what it does: nothing may say "Listening" while no word can arrive.
        { Good with { OpenMic = true, Muted = true, Voice = true, Held = true }, MicDoes.Muted },
        { Good with { OpenMic = true, Paused = "The PC is locked.", Voice = true }, MicDoes.Paused },
        { Good with { OpenMic = true, Capturing = false, Trying = true }, MicDoes.Reconnecting },
        { Good with { OpenMic = true, Capturing = false }, MicDoes.Unavailable },
        { Good with { OpenMic = true, Speech = "Speech is not set up." }, MicDoes.Paused },
        { Good with { OpenMic = true, Voice = true, Works = true, Speaks = true }, MicDoes.Hearing },
        { Good with { Held = true, Voice = true, Speaks = true }, MicDoes.Hearing },
        { Good with { OpenMic = true, Works = true, Speaks = true }, MicDoes.Speaking },
        { Good with { Works = true }, MicDoes.Processing },
        // Somebody speaks between two holds: that is not for Onyx, so it does not claim to hear it.
        { Good with { Voice = true }, MicDoes.Ready },
        // A Bluetooth headset is closed until the key, on purpose.
        { Good with { Capturing = false, Resting = true }, MicDoes.Ready },
        { Good with { Capturing = false, Resting = true, Fault = MicFault.None }, MicDoes.Unavailable },
    };

    [Theory, MemberData(nameof(Table))]
    public void OneStateAtATime(MicFacts facts, MicDoes does)
    {
        var now = MicState.Of(facts);
        Assert.Equal(does, now.Does);
        Assert.Equal(facts is { Capturing: true, Muted: false, Paused: null }, now.Live);
        Assert.Equal(does == MicDoes.Unavailable, now.Retry);
    }

    [Fact]
    public void ItSaysWhyWordsWereLeftAlone()
    {
        var open = Good with { OpenMic = true };
        Assert.Contains("your voice", MicState.Of(open with { Ignored = ("That did not sound like your voice.", "Hold the talk key.") }).Why);
        Assert.Contains("Say “Onyx” first", MicState.Of(open with { Call = true }).Why);
        Assert.Contains("mute button", MicState.Of(open with { Flat = 30 }).Why);
        Assert.Equal("Just talk.", MicState.Of(open with { Flat = 3 }).Why);
    }

    [Fact]
    public void ItSleepsUntilItsName()
    {
        var open = Good with { OpenMic = true, Asleep = true };
        Assert.Equal("Sleeping", MicState.Of(open).Title);
        Assert.Contains("Onyx", MicState.Of(open).Why);
        Assert.True(MicState.Of(open).Live);
        Assert.Equal("Hearing speech", MicState.Of(open with { Voice = true }).Title);
    }

    [Theory]
    [InlineData(0x80070005, "Privacy")]
    [InlineData(0x8889000A, "Another program")]
    [InlineData(0x88890004, "disconnected")]
    [InlineData(0x88890010, "sound service")]
    [InlineData(0x80004005, "80004005")]
    public void AFaultSaysWhatToDo(uint code, string says) => Assert.Contains(says, MicFault.Of(unchecked((int)code)));

    /// <summary>The owner's log, 24 to 26 December: a program behind Onyx kept the key for itself, and each hold was cut every 218 ms.</summary>
    [Fact]
    public void AHeldKeyIsNotTakenForLostWhileItStillRepeats()
    {
        for (long ms = 0; ms < 10_000; ms += 100)
            Assert.False(Desktop.LostKeyUp(seen: false, downNow: false, ms, sinceRepeat: ms < 1000 ? ms : ms % 33), $"cut after {ms} ms");
        // Let go while another window kept that from Onyx: then the repeating ends.
        Assert.True(Desktop.LostKeyUp(false, false, 5000, 1300));
        // Windows knew the key, and now it is up: at once.
        Assert.True(Desktop.LostKeyUp(true, false, 400, 400));
        Assert.False(Desktop.LostKeyUp(true, true, 400, 400));
    }

    /// <summary>Caps Lock, the Copilot key and F13 to F24: Windows never shows them as down.</summary>
    [Fact]
    public void AKeyThatOnyxKeepsIsLostWhenItStopsRepeating()
    {
        Assert.True(Desktop.LostKeyUp(seen: false, downNow: false, sinceDown: 5000, sinceRepeat: 1300, kept: true));
        Assert.False(Desktop.LostKeyUp(false, false, 5000, 500, kept: true));
        // It never repeated, so its silence tells nothing.
        Assert.False(Desktop.LostKeyUp(false, false, 60_000, 60_000, kept: true));
    }

    [Fact]
    public void WhatKindOfFailureItWasIsNamedWithoutAWordOfIt()
    {
        Assert.Equal("AI, usage limit reached", Trouble.Of(new BrainError("You have hit your limit. It resets at 7 pm.")));
        Assert.Equal("AI, not signed in", Trouble.Of(new BrainError("Claude Code is not signed in.")));
        foreach (var said in new[] { "Claude: Not logged in · Please run /login", "Claude: OAuth token has expired", "Claude: Failed to authenticate." })
        {
            Assert.True(Trouble.SignedOut(new BrainError(said)), said);
            Assert.True(Trouble.Lasts(new BrainError(said)), said);
        }
        Assert.False(Trouble.SignedOut(new BrainError("Claude took too long, so I stopped. Try again.")));
        Assert.Equal("took too long", Trouble.Of(new TaskCanceledException()));
        Assert.DoesNotContain("secret", Trouble.Of(new BrainError("secret words")));
        Assert.DoesNotContain("secret", Trouble.Of(new InvalidOperationException("secret words")));
    }
}
