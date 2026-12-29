using System.IO;
using Onyx.Core;

namespace Onyx.App;

/// <summary>What the owner said on other days. It lies apart from <see cref="talk"/>, whose words back amounts, let a rule be kept and lead back to windows.</summary>
internal sealed partial class Engine
{
    private sealed partial class Job
    {
        /// <summary>Text of a window went to the AI, so its answers may hold some of it.</summary>
        public bool Fed;
        /// <summary>What <see cref="Notes"/> found for it, once for all its rounds.</summary>
        public string? Notes;
        /// <summary>It typed into a box for a code or at a sign-in page, also without the AI, which is when nobody read the window.</summary>
        // shortcut: a row of boxes without any name is only known when the AI has read the page; ask Windows for the boxes beside it if one is kept.
        public bool Coded;
    }

    /// <summary>How many requests that are no longer in <see cref="talk"/> the page shows.</summary>
    private const int MostKept = 200;
    private Memory? kept;

    /// <summary>From now on the requests are kept on the disk too, and those of earlier days are there. An engine without it knows only its own.</summary>
    public async void Remembers(Memory memory)
    {
        kept = memory;
        await memory.Loaded;
        Draw();
        GoesOn();
    }

    /// <summary>The newest ones of other runs, and of this one what <see cref="talk"/> has let go.</summary>
    private IEnumerable<(DateTime At, Done Done)> Earlier()
    {
        if (kept is null) return Array.Empty<(DateTime, Done)>();
        var here = talk.Select(t => t.Done.Id).ToHashSet();
        return kept.All.Where(k => !here.Contains(k.Id)).TakeLast(MostKept).Select(k => (k.At, new Done(k.Id, k.Said, k.App, Array.Empty<string>(), k.Answer, k.End) { Unsure = k.Unsure }));
    }

    /// <summary>The disk first: what the page no longer shows must be gone.</summary>
    private bool Deletes(Func<Memory, bool> change)
    {
        if (kept is null || change(kept)) return true;
        Finish("That could not be deleted from the disk. Try again.", failed: true);
        return false;
    }

    /// <summary>Keeps the owner's words. Not a scroll or a key, nothing with a password or a code in it, and nothing said in front of a password app.</summary>
    private void Remember(Job j, Done done) => Beside("memory", () => { Keeps(j, done); return true; }, false);

    private void Keeps(Job j, Done done)
    {
        // A fact has its own list, so that it is gone everywhere once it is forgotten.
        if (kept is null || j.Passing || j.Fact || done.Said.Length == 0) return;
        if (new[] { j.Home?.Name, j.Home?.Exe, j.Start }.Any(a => a is not null && Safety.IsPasswordApp(a))) return;
        // "What is the password?" makes the bare answer one.
        if (Recall.Secret($"{j.Asked?.Question} {done.Said}")) return;
        // The boxes tell what belongs in them: a code that is dictated digit by digit is never called one.
        if (j.Coded || j.Boxes.Any(b => Recall.Entry(b.Title, b.Labels)) && (j.TypeChars > 0 || Recall.Dictates(done.Said))) return;
        // A price out of the Taiba folder may be another one tomorrow.
        // The names of what stands in a browser or a chat go along with every request, and they may be patients'. A question back is made of such names.
        var shown = j.Question is not null || j.Home is { } home && (Browsers.Contains(home.Exe) || Safety.Chats(home.Exe, home.Name));
        var open = !(shown || j.Fed || j.Hospital is { Length: > 0 } || j.Mark.Read || j.Looks > 0 || j.Page is not null || Core.Sees.Reads(j.Text));
        var answer = open && done.Answer is { } a && !Recall.Secret(a) ? Recall.Clean(a) : null;
        kept.Add(new Memo(DateTime.Now, Recall.Clean(done.Said), done.App, done.End, answer, j.Unsure, j.Near) { Id = j.Id });
    }

    /// <summary>
    /// What the owner said on other days that fits this request, for the AI alone: no list that backs an amount, keeps a rule or unlocks a step has
    /// it. While a call or sound is near only a question gets it: the owner wants every answer, and a message must not take from it what a film asked for.
    /// </summary>
    private string Notes(Job j)
    {
        j.Facts = Remembering(j) ? settings.Facts : new();
        return (j.Notes ??= Beside("memory", () => Found(j), "") + Beside("taiba", () => taiba?.Pages(j.Text) ?? "", "")) + Hospital(j) + Papers(j) + Lasting.Lines(j.Facts, settings.Rules.Count, j.Whole);
    }

    private static bool Remembering(Job j) => j.Near == Nearby.Quiet || Core.Sees.Reads(j.Text) || Wants.IsMatch(j.Text);
    private static readonly System.Text.RegularExpressions.Regex Wants = new(@"^\W*(?:(?:onyx|please|can you|could you)\W+)*(?:tell me|remind me what|list)\b|^\W*(?:قول ?لي|قولي|احكي ?لي|خبرني|ذكرني)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private string Found(Job j)
    {
        if (kept is null || !Remembering(j)) return "";
        // The turn has these already.
        var here = talk.TakeLast(PromptTalk).Select(t => t.Done.Id).ToHashSet();
        return Recall.Lines(Recall.Find(kept.All.Where(k => !here.Contains(k.Id)).ToList(), j.Whole, DateTime.Now));
    }

    private static IReadOnlyList<string> Fed(Job j, IReadOnlyList<string> text) { j.Fed |= text.Count > 0; return text; }
}
