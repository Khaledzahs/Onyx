using System.Diagnostics;
using Onyx.Core;

namespace Onyx.App;

/// <summary>The yes to a step that was left out, and the words that ask for it.</summary>
internal sealed partial class Engine
{
    private sealed partial class Job
    {
        /// <summary>The very step that <see cref="Granted"/> is for. Null: the message that Onyx typed and did not send.</summary>
        public Verdict.Needs? ForStep;
        /// <summary>The step that runs now is that one, and it was done. A yes counts once.</summary>
        public bool ByYes, YesUsed;
        /// <summary>For this kind the words from before the yes were not enough, and they are not for a second step either.</summary>
        public Act? Closely;
    }

    /// <summary>When the talk key went down for words that did not come yet, on <see cref="clock"/>.</summary>
    private double? talkAt;

    /// <summary>When these words began, on <see cref="clock"/>. Null: nobody knows. Typed words begin when they come.</summary>
    private double? Began(Said said)
    {
        var now = clock.Elapsed.TotalMilliseconds;
        return heardAt?.Voice is { } voice ? now - Stopwatch.GetElapsedTime(voice).TotalMilliseconds : said.OpenMic ? null : talkAt ?? now;
    }

    /// <summary>
    /// A step that a plain "do it" in a call is enough for. Never what deletes, pays, installs, allows, turns off, runs a command, opens a guarded
    /// app or confirms nobody knows what, nor what reaches a customer or a colleague through the inbox. A message goes out like that only when Onyx typed
    /// it (<see cref="Meant(Job, Verdict.Needs, string)"/> looks again), and a file never.
    /// </summary>
    private bool Mild(Job j, Verdict.Needs step) => !step.ByName && (step.Act == Act.Search || step.Act == Act.Change && !IsInbox(desk.Title(j.Home?.Hwnd ?? desk.Foreground)) && !IsInbox(desk.Title(desk.Foreground))
        || step.Act == Act.Send && (j.Unsure ? j.Ours : typed.ContainsKey(desk.Foreground)));

    /// <summary>Over loudspeakers the friend could say it too.</summary>
    private bool Plain(Job j, Verdict.Needs step) => Nearby == Nearby.Call && !Speakers && Mild(j, step);

    /// <summary>These words allow the step that was left out. What was begun before the question was not about it.</summary>
    private bool Allows(Said said, Job j, Verdict.Needs step, long at, nint window, string title) => Began(said) >= at
        // "Onyx, can you please" and a breath: the request is still to come.
        && (said.Sure ? !Asked.Pleads(said.Text) || Mild(j, step)
            : said.Near == Nearby.Quiet ? !Strict(j, step.Act) && !step.ByName
            : Asked.Bids(said.Text) && Plain(j, step) && clock.ElapsedMilliseconds - at < limits.PlainMs && touchedAt < at && desk.Foreground == window && !Later.Renamed(title, desk.Title(window)));

    /// <param name="named">Without the name it did not count.</param>
    private string Wanted(Job j, Verdict.Needs step, bool named) =>
        $"Not done: {step.What}. Say “{(named || (Nearby == Nearby.Quiet ? (step.Act == Act.Send && j.Unsure && !j.Ours) || step.ByName || Strict(j, step.Act) : !Plain(j, step)) ? "Onyx, do it" : "do it")}” if you want it.";

    /// <summary>The owner's yes was for this very step, and nothing came of it yet.</summary>
    private bool AgreedTo(Job j, Verdict.Needs step) => j.Granted is not null && !j.YesUsed
        && (j.ForStep is { } named ? named.What == step.What : step is { Act: Act.Send, ByName: false } && typed.ContainsKey(desk.Foreground)) && (j.ByYes = true);
}
