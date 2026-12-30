using Onyx.Core;

namespace Onyx.App;

/// <summary>What <see cref="Misheard.Repair"/> put right in the owner's words.</summary>
/// <param name="From">The words as they were heard.</param>
internal sealed record Mended(string From, IReadOnlyList<(string Was, string Is)> Words);

/// <summary>Names heard right (<see cref="Misheard"/>), and what the owner puts right after a request, by voice or by hand (<see cref="Correction"/>).</summary>
internal sealed partial class Engine
{
    private sealed partial class Job
    {
        public Mended? Mended => said.Mended;
        /// <summary>The words of the owner that this request put right. Learnt when it ends well.</summary>
        public (Correction By, Mended? Before)? Corrects;
    }

    private (IReadOnlyList<string> Apps, Taiba? Hospital, Misheard Ear)? ear;

    /// <summary>A correction stays as it was heard: "no, I said Quilbo" must not become the Quilby that it puts right.</summary>
    private (string Text, Mended? Put) Mend(string text) => Newest() is not null && Correction.Shaped(text) ? (text, null) : Repaired(text);

    private (string Text, Mended? Put) Repaired(string text) => Beside("ear", () =>
    {
        if (ear is not { } e || e.Apps != appNames || e.Hospital != taiba)
            ear = e = (appNames, taiba, new(settings.Known, appNames, Spelling.Ordinary, taiba?.Doctors.Select(d => d.NameEn)));
        var right = e.Ear.Repair(text, out var words);
        return (right, words.Count == 0 ? null : new Mended(text, words));
    }, (text, null));

    /// <summary>"Habibi is Torvenko, always remember that." It is kept at once and without the AI. A voice in a call or a film sets nothing.</summary>
    private bool Names(Said said)
    {
        if (Question is not null || said.Near != Nearby.Quiet) return false;
        if (Core.Naming.Gone(said.Text, settings.Known) is var (old, who))
        {
            settings.Known.Change(who.Name, who with { Called = who.Called.Where(c => c != old).ToList() });
            // A rule of before that says the same goes by its number, and the AI knows that.
            if (Called().Find(old).Any(n => Core.Known.Same(n.Name, who.Name))) return false;
            Say($"OK, “{old}” is no longer {who.Name}.{Unsaved}");
            return true;
        }
        if (Core.Naming.Of(said.Text, settings.Known, Spelling.Ordinary) is not var (called, name)) return false;
        Say(Nickname(called, name).Says);
        return true;
    }

    private (bool Kept, string Says) Nickname(string called, string name)
    {
        settings.Known.Call(name, called);
        if (settings.Known.Find(called).Count == 0) return (false, "The list of names is full. Take one out in Settings first.");
        var who = Called().Find(called);
        return (true, who.Count == 1 ? $"OK, “{called}” is {who[0].Name}.{Unsaved}" : $"OK. “{called}” is {string.Join(" and ", who.Select(w => w.Name))} now, so I will ask which one.{Unsaved}");
    }

    /// <summary>The names with all that the owner calls them. Rules from before there was this list say some of it, and stay as they are.</summary>
    private Known Called() => settings.Known.And(settings.Rules.Select(Standing.Names).OfType<(string, string)>());

    /// <summary>The request that a correction would be for: the one that asks something now, or the newest.</summary>
    private Job? Newest() => asks.Count > 0 ? asks[0].Job : jobs.Concat(past).MaxBy(j => (j.SpokenAt, j.Id)) is { } j && (!j.Ended || Recently(j.EndedAt)) ? j : null;

    /// <summary>
    /// "No, I said Notion" right after "open Motion": the request runs again with the right word, when it has done nothing that counts yet. Else the
    /// words go where they always went, and what they put right is learnt when that ends well. False: they are not, or not surely, a correction.
    /// </summary>
    private bool Corrected(Said said)
    {
        mends = null;
        if (Newest() is not { } was || said.Near != Nearby.Quiet || OpenTalk.Kind(said.Text) is OpenTalkKind.Stop or OpenTalkKind.Off) return false;
        if (Correction.Of(said.Text, was.Text, settings.Words.Concat(appNames)) is not { } right) return false;
        // Whom a message is for, and an app that runs commands, never change by a voice that may be another's.
        if (!said.Sure && (Misheard.Keeps(right.Text) || Misheard.Guarded(right.Right))) return false;
        if (!Untouched(was) || !Ready) { mends = (right, was.Mended); return false; }
        // Their word may be misheard again, but it never becomes the one they just took back.
        var (text, put) = Repaired(right.Text);
        if (put?.Words.Any(w => Core.Known.Same(w.Is, right.Wrong)) != false) (text, put) = (right.Text, null);
        else if (put.Words.FirstOrDefault(w => w.Was == right.Right).Is is { } name) right = right with { Right = name };
        Again(was, right, said with { Text = text, Heard = put?.From, Mended = put });
        return true;
    }

    /// <summary>For the request that the words go to now, when they do not begin it anew.</summary>
    private (Correction, Mended?)? mends;

    private void Take(Job j) { if (mends is { } right) (j.Corrects, mends) = (right, null); }

    private void Again(Job was, Correction right, Said said)
    {
        Quit(was);
        Forget();
        var j = Begin(said);
        j.Corrects = (right, was.Mended);
    }

    /// <summary>It ends without a word and leaves no question.</summary>
    private void Quit(Job j)
    {
        asks.RemoveAll(a => a.Job == j); j.Answered = true;
        if (!jobs.Remove(j)) return;
        j.Mark.Stopped = true; Log(j);
        j.Ended = true; j.Cts.Cancel();
    }

    /// <summary>What a correction taught, for the end of the line. Only a name is learnt, and never one person's for another's (<see cref="Known.Learn"/>).</summary>
    private string Learnt(Job j)
    {
        if (j.Corrects is not var (right, before) || j.Question is not null || j.Mark.Failed || j.Mark.Ignored || j.Undone) return "";
        j.Corrects = null;
        // It was put right wrongly before. What was heard then is what counts.
        var heard = before?.Words.FirstOrDefault(w => Core.Known.Same(w.Is, right.Wrong)).Was ?? right.Wrong;
        foreach (var n in settings.Known.Find(heard).Where(n => heard != right.Wrong && !Core.Known.Same(n.Name, right.Right)))
            settings.Known.Change(n.Name, n with { Misheard = n.Misheard.Where(m => !Core.Known.Same(m, heard)).ToList() });
        // It was heard right, so it is a name of its own.
        if (Core.Known.Same(heard, right.Right)) return settings.Known.Add(right.Right) ? $" “{right.Right}” stays as it is from now on." : "";
        var who = settings.Known.Find(right.Right);
        // Real words are a name when the owner has it on the list.
        if (who.Count > 1 || !right.Teaches(heard, w => who.Count == 0 && Spelling.Ordinary(w))) return "";
        var name = who is [var one] ? one.Name : right.Right;
        return settings.Known.Learn(name, heard) ? $" “{heard}” is {name} from now on." : "";
    }

    // ---- by hand ----------------------------------------------------------------------------------------------------

    /// <summary>The owner clicked their words on the pill to change them. The request stops, so that nothing goes out while they type. Null: there is none.</summary>
    public string? Edit()
    {
        if (jobs.Where(j => !j.Short).MaxBy(j => j.SpokenAt) is not { } j) return null;
        edited = j;
        Quit(j);
        if (!past.Contains(j)) Keep(j);
        Finish("Change the words, then press Enter");
        return j.Sentence;
    }

    private Job? edited;

    /// <summary>They closed the box instead. What they type later is a request of its own.</summary>
    public void Unedited() => edited = null;

    /// <summary>The words as they changed them. When something was done already, the AI hears that they correct it, so that nothing happens twice.</summary>
    public void Edited(string text)
    {
        if (Trail.On) Trail.Note("typed", new { words = text });
        var was = edited; edited = null;
        if (was is null || Correction.Between(was.Sentence, text) is not { } right) { Handle(text, byHand: true); return; }
        if (Untouched(was) && Ready) { Again(was, right, new Said(text)); return; }
        Handle("No, I said " + text, byHand: true);
        if (jobs.MaxBy(j => j.SpokenAt) is { } now) now.Corrects ??= (right, was.Mended);
    }
}
