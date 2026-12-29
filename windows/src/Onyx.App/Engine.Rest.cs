using Onyx.Core;

namespace Onyx.App;

/// <summary>A sentence that breaks off waits for its rest, words can be taken back, and "what are you doing" is answered from what runs.</summary>
internal sealed partial class Engine
{
    private const string NotYet = "not sent yet: the owner just added something. If it does not change the message, send it now. If it does, type the whole message anew, which takes the place of the one in the box";

    /// <summary>The words that wait: "and while you're doing that I want you to".</summary>
    private Said? open;

    /// <summary>
    /// The owner drew breath in the middle of a sentence, so it waits and the next words are joined to it. True: there is nothing to do with
    /// <paramref name="said"/> yet. An answer can be any words, so with an open question nothing waits.
    /// </summary>
    private bool Waits(ref Said said)
    {
        if (open is { } first)
        {
            open = null;
            // "Never mind" is about what they were saying. "Stop" is for all that runs.
            if (Which.Refuses(said.Text)) { Finish("OK"); return true; }
            if (OpenTalk.Kind(said.Text) == OpenTalkKind.Stop) return false;
            if (!Joint.Goes(first.Text, said.Text)) Broke(first);
            // "And while you're doing that I want you to", "open Excel": the order is all there is, and needs no AI.
            // The two parts of any other sentence allow only what both of them would.
            else if (!Joint.Bare(first.Text) || !Which.Orders(said.Text)) said = new Said($"{first.Text.TrimEnd(' ', '.', ',', '…')} {said.Text}", first.OpenMic || said.OpenMic, null, first.Sure && said.Sure, Near: first.Near == Nearby.Quiet ? said.Near : first.Near, Mended: said.Mended ?? first.Mended);
        }
        if (Question is not null || !Ready || Asked.Agrees(said.Text) || !Joint.Open(said.Text)) return false;
        open = said;
        Finish(Native.Prefix(said.Text, 60) + "…", longer: true);
        _ = Expire(said);
        return true;
    }

    /// <summary>No rest came.</summary>
    private async Task Expire(Said said)
    {
        var (since, generation, most) = (clock.ElapsedMilliseconds, Generation, Joint.Answerable(said.Text) ? limits.PauseMs : limits.RestOfMs);
        // A television may go on for ever, so its sound holds the sentence only for a while.
        bool Speaks(long now) => Listening || (now < heldUntil && now - since < 3 * limits.RestOfMs);
        while (clock.ElapsedMilliseconds is var now && (now - since < most || Speaks(now))) { await Task.Delay(20); if (open != said) return; }
        open = null;
        if (Generation == generation) Broke(said);
    }

    /// <summary>What was whole in the sentence begins. What it broke off in is never done or sent, and the owner hears that.</summary>
    private void Broke(Said said)
    {
        var whole = Joint.Whole(said.Text);
        if (whole.Length > 0) Take(said with { Text = whole }, whole);
        if (Joint.Answerable(said.Text)) return;
        Finish("I did not hear the rest" + (whole.Length > 0 ? "." : $" of “{Native.Prefix(said.Text, 60)}”."));
        // In the room it can have been for somebody else.
        if (said.Sure) Told?.Invoke(Tell.Question, Status);
    }

    /// <summary>"Cancel that one" while words wait that the AI has not read yet, or is reading: only these are taken back, and the job goes on.</summary>
    private bool Unsays(Job j, string text)
    {
        if (!jobs.Contains(j) || j.Added.Count <= (j.Does == Doing.Thinking ? j.ToldBefore : j.Told) || !Which.StopsLast(text)) return false;
        var words = j.Added[^1];
        j.Added.RemoveAt(j.Added.Count - 1);
        // The plan that is being written has them too.
        if (j.Told > j.Added.Count) { j.Told = j.Added.Count; j.Corrected = true; }
        j.Spoke.Remove((words.Text, words.Chat));
        Finish($"Left out: {Native.Prefix(words.Text, 60)}");
        return true;
    }

    /// <summary>"Don't tell Omar" before the AI has made jobs of a request with several wishes: only that wish is gone.</summary>
    private bool TakesBack(Job j, string text)
    {
        if (!jobs.Contains(j) || j.Mark.Steps > 0 || Which.CallsOff(text, j.Text) is not { } wish) return false;
        var (old, rest) = (j.Text, Which.Without(j.Text, wish));
        if (rest == old || rest.Length == 0) return false;
        (j.Text, j.Label) = (rest, Which.Label(rest));
        j.Spoke = j.Spoke.Select(w => w.Text == old ? (rest, w.Chat) : w).ToList();
        j.Trail.Add("the owner took back " + Prompt.Quote(wish));
        // The plan that is being written still has it.
        j.Corrected = true;
        Finish($"Left out: {Native.Prefix(wish, 60)}");
        return true;
    }

    /// <summary>"What are you doing": it needs no AI, and is no news for the job that runs. Somebody in the room may ask a friend, so without the name only while something runs.</summary>
    private bool Tells(Said said)
    {
        if (Question is not null || !Which.AsksWhat(said.Text)) return false;
        var now = jobs.FindAll(j => !j.Short);
        if (!said.Sure && (now.Count == 0 || said.Near != Nearby.Quiet)) return false;
        Say(now.Count switch
        {
            0 => "Nothing right now.",
            1 => $"I'm working on “{Native.Prefix(now[0].Text, 60)}”.",
            _ => $"I'm working on {now.Count} things: {string.Join(", ", now.Select(j => j.Label))}.",
        });
        return true;
    }
}
