using System.Diagnostics;
using System.Text.Json;

namespace Onyx.Core.Tests;

/// <summary>What is known of a command that was missed, whatever step it was lost at, and that no word of it is kept.</summary>
public class AttemptsTests
{
    private static readonly long Second = Stopwatch.Frequency, Now = 1000 * Stopwatch.Frequency;
    private static readonly MicNow Open = new(true, true, "Listening", "", "Right Ctrl"), Key = Open with { OpenMic = false, State = "Ready" };

    private static void Loud(Attempts a, float level, double from = -10, double to = 0, int rate = 16000)
    {
        for (var at = from; at < to; at += 0.02) a.Sound(Enumerable.Range(0, rate / 50).Select(i => i % 2 == 0 ? level : -level).ToArray(), rate, Now + (long)(at * Second));
    }

    private static Attempts With(params (string What, object Facts, double At)[] steps)
    {
        var a = new Attempts();
        Loud(a, 0.05f);
        foreach (var (what, facts, at) in steps) a.Note(what, facts, Now + (long)(at * Second));
        return a;
    }

    [Theory]
    [InlineData("another voice", Lost.Voice)]
    [InlineData("no words", Lost.Words)]
    [InlineData("recognition failed", Lost.Words)]
    [InlineData("silence", Lost.Input)]
    [InlineData("muted", Lost.Input)]
    [InlineData("no microphone", Lost.Input)]
    [InlineData("not ready", Lost.Words)]
    [InlineData("tap", Lost.TalkKey)]
    [InlineData("shortcut", Lost.TalkKey)]
    [InlineData("stopped", Lost.Routing)]
    [InlineData("own voice", Lost.Routing)]
    [InlineData("spoken over", Lost.Routing)]
    [InlineData("their talk", Lost.Routing)]
    [InlineData("too long", Lost.Routing)]
    [InlineData("long talk", Lost.Routing)]
    [InlineData("tail of a long talk", Lost.Routing)]
    [InlineData("no request", Lost.Routing)]
    public void EveryReasonForLeavingItAloneIsTold(string reason, Lost where)
    {
        var mark = With(("speech began", new { id = "U1" }, -4), ("dropped", new { id = "U1", reason }, -3)).Mark(Open, Now);
        Assert.Equal(where, mark.Where);
        Assert.DoesNotContain("I left it alone: ", mark.Says);
        Assert.EndsWith(".", mark.Says);
    }

    [Fact]
    public void AnotherVoiceSaysHowFarItWas()
    {
        var mark = With(("speech began", new { id = "U1" }, -4), ("owner check", new { who = "other", like = 0.31, limit = 0.4, seconds = 1.4 }, -3.1), ("dropped", new { id = "U1", reason = "another voice" }, -3)).Mark(Open, Now);
        Assert.Contains("(alike 0.31, needed 0.40)", mark.Says);
    }

    [Fact]
    public void AFailureAfterTheWordsIsNoFailureToHear()
    {
        (string, object, double)[] understood = [("speech began", new { id = "U1" }, -9), ("accepted", new { id = "U1", words = "open the door" }, -8), ("request began", new { id = "R7" }, -8)];
        Assert.Equal(Lost.Nowhere, With(understood).Mark(Open, Now).Where);
        Assert.Equal(Lost.Ai, With([.. understood, ("request failed", new { id = "R7", category = "network" }, -5)]).Mark(Open, Now).Where);
        Assert.Equal(Lost.Routing, With([.. understood, ("request ended", new { id = "R7", end = "was not for Onyx" }, -5)]).Mark(Open, Now).Where);
        Assert.Equal(Lost.Playback, With([.. understood, ("request ended", new { id = "R7", end = "done" }, -5), ("voice failed", new { error = "TimeoutException" }, -4)]).Mark(Open, Now).Where);
        Assert.Equal(Lost.Nowhere, With([.. understood, ("request ended", new { id = "R7", end = "done" }, -5)]).Mark(Open, Now).Where);
    }

    [Fact]
    public void WhatIsSaidInAHoldBelongsToTheHold()
    {
        var a = With(("hold began", new { id = "K1" }, -9), ("speech began", new { id = "U4", held = true }, -8), ("reading", new { id = "U4", ms = 50 }, -7), ("hold ended", new { id = "K1" }, -6), ("dropped", new { id = "K1", reason = "stopped" }, -5));
        Assert.Equal("K1", Assert.Single(a.All).Id);
        Assert.Equal(Lost.Routing, a.Mark(Key, Now).Where);
    }

    [Fact]
    public void TheMissedOneIsFoundThoughTheOwnerSaidItAgain()
    {
        var mark = With(("speech began", new { id = "U1" }, -12), ("dropped", new { id = "U1", reason = "another voice" }, -11), ("speech began", new { id = "U2" }, -6), ("accepted", new { id = "U2", words = "x" }, -5)).Mark(Open, Now);
        Assert.Equal((Lost.Voice, "U1"), (mark.Where, mark.Row["attempt"]));
    }

    [Fact]
    public void WithoutAnyAttemptTheMicrophoneTellsWhy()
    {
        Assert.Equal(Lost.Input, new Attempts().Mark(Open, Now).Where);
        Assert.Contains("muted", new Attempts().Mark(new(true, false, "Muted", "The microphone is closed.", "Right Ctrl"), Now).Says);
        (Lost, string) Of(float level, MicNow mic) { var a = new Attempts(); Loud(a, level); var m = a.Mark(mic, Now); return (m.Where, m.Says); }
        Assert.Equal(Lost.Input, Of(0.0001f, Open).Item1);
        Assert.Equal(Lost.Quiet, Of(0.003f, Open).Item1);
        Assert.Contains("50 %", Of(0.003f, Open).Item2);
        Assert.Equal(Lost.Speech, Of(0.05f, Open).Item1);
        Assert.Equal((Lost.TalkKey, true), (Of(0.05f, Key).Item1, Of(0.05f, Key).Item2.Contains("Right Ctrl")));
        // The sound stopped a while ago.
        var dead = new Attempts(); Loud(dead, 0.05f, -20, -9);
        Assert.Equal((Lost.Input, "No sound arrived from the microphone."), (dead.Mark(Open, Now).Where, dead.Mark(Open, Now).Says));
    }

    [Fact]
    public void WhatIsLongerAgoIsAnotherStory() =>
        Assert.Equal(Lost.Speech, With(("speech began", new { id = "U1" }, -50), ("dropped", new { id = "U1", reason = "another voice" }, -49)).Mark(Open, Now).Where);

    [Fact]
    public void LostAndDistortedSoundIsNoticed()
    {
        var a = new Attempts();
        Loud(a, 0.05f, -10, -6); Loud(a, 0.05f, -4.5, 0);
        Assert.Equal(1.5, Convert.ToDouble(a.Mark(Open, Now).Row["lost_s"]), 1);
        // A device that was closed on purpose lost nothing.
        var b = new Attempts();
        Loud(b, 0.05f, -10, -6); b.Closed(); Loud(b, 0.05f, -4.5, 0);
        Assert.Equal(0.0, b.Mark(Open, Now).Row["lost_s"]);
        var c = new Attempts(); Loud(c, 1f, -2);
        Assert.True((int)c.Mark(Open, Now).Row["clipped"]! > 1000);
    }

    /// <summary>A PC that is busy gives the buffers late and then all at once.</summary>
    [Fact]
    public void LateBuffersAreNoLoss()
    {
        var a = new Attempts();
        for (var n = 0; n < 500; n++) a.Sound(new float[320], 16000, Now - 10 * Second + (n / 5 * 5 + 5) * Second / 50);
        Assert.Equal(0.0, a.Mark(Open, Now).Row["lost_s"]);
    }

    [Fact]
    public void NoWordAndNoNameIsKept()
    {
        var a = With(("speech began", new { id = "U1" }, -4), ("accepted", new { id = "U1", words = "write to Fatima", why = "Fatima", device = "Desk of Fatima" }, -3), ("spoken", new { voice = "onyx", words = "Fatima has it", all = "Fatima" }, -2), ("typed", new { words = "Fatima" }, -1));
        var row = JsonSerializer.Serialize(a.Mark(Open, Now).Row) + JsonSerializer.Serialize(a.Finished(Now, true));
        Assert.DoesNotContain("Fatima", row);
        Assert.Contains("\"words\":3", row);
    }

    [Fact]
    public void EachAttemptIsCountedOnceAndOnlyWhenItIsOver()
    {
        var a = With(("hold began", new { id = "K1" }, -60), ("dropped", new { id = "K1", reason = "tap" }, -59), ("hold began", new { id = "K2" }, -1));
        Assert.Equal("K1", Assert.Single(a.Finished(Now))["id"]);
        Assert.Empty(a.Finished(Now));
        Assert.Equal("K2", Assert.Single(a.Finished(Now, true))["id"]);
    }

    [Fact]
    public void ItStaysSmall()
    {
        var a = new Attempts();
        for (var n = 0; n < 5000; n++) { a.Note("speech began", new { id = $"U{n / 100}" }, Now); a.Note("microphone", new { state = "Listening" }, Now); }
        for (var n = 0; n < 500; n++) a.Note("speech began", new { id = $"U{1000 + n}" }, Now);
        Assert.True(a.All.Count <= 60 && a.All.All(x => x.Steps.Count <= 80));
    }
}
