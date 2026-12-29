using System.Diagnostics;
using Onyx.Core;

namespace Onyx.App;

/// <summary>What spares a turn of the AI: going to a window that is open, and giving the next turn at once what the AI would only ask for.</summary>
internal sealed partial class Engine
{
    /// <summary>"Go back to cloud", "take me to YouTube": the one open window that is meant, or the site. Null: no such words, or none or more than one fits, so the AI decides.</summary>
    /// <param name="known">What the grammar knew. It stays, unless that is an app that is not there.</param>
    /// <param name="front">The window that they look at.</param>
    private async Task<Local?> Switch(Job j, Local? known, nint front)
    {
        if (known is not null && !(known is Local.Steps { Items: [Step.Open o] } s && !(desk.Find(o.Name) is { } app && (app.Exact || !s.Exact)))) return known;
        if (j.Near != Nearby.Quiet || Going.Of(j.Text) is not { } to || await Part(desk.OpenWindows, j.Token) is not { } windows) return known;
        var fits = windows.Where(w => to.App(w.App)).ToList();
        if (fits.Count == 0) fits = windows.Where(w => to.Titled(w.Title, w.App)).ToList();
        // The title of a page brings no terminal up: only their words do.
        if (fits is [var one] && one.Id != (int)front && Safety.CheckWindow(one.App, desk.Of(one.Id)?.Exe ?? "", Goal(j)) is Verdict.Allow)
        {
            j.Listed = (windows, Array.Empty<RectD>());
            return new Local.Steps(new[] { new Step.Window(windows.ToList().IndexOf(one) + 1) });
        }
        return fits.Count == 0 && to.Site is { } site ? new Local.Steps(new[] { new Step.Web(site, "") }) : known;
    }

    /// <summary>The words that may name the window to go to. The name in them alone too, since "لكلود" is "to Claude" in one word. Never one that the AI wrote.</summary>
    private static IReadOnlyList<string> Goal(Job j) => !j.Split && j.From is null && Going.Of(j.Text) is { } to ? Naming(j).Append(to.Name).ToList() : Naming(j);

    /// <summary>The open windows for a turn that did not ask for them: a title goes along only where it or its app was named, and never one that can hold a token.</summary>
    private List<Place> Named(Job j, IReadOnlyList<Place> all)
    {
        var said = Naming(j);
        return all.Select(w => About(w, said) && desk.Of(w.Id) is { } f && !Secret(f) ? w : w with { Title = "" }).ToList();
    }

    private static bool About(Place w, IReadOnlyList<string> said) => Safety.Named(w.App, said) || said.Any(words => Going.Touches(words, w.Title, w.App));

    /// <summary>A step missed for want of the list of windows or a picture. The next turn has it, so the AI need not ask.</summary>
    /// <returns>The picture to take.</returns>
    private async Task<Step.See?> Supply(Job j, Step step, Miss miss, Shot shot)
    {
        if (step is Step.Window or Step.Open)
        {
            try { if (await ListWindows(j) is var all) j.Listed = step is Step.Window ? all : (Named(j, all.Windows), all.Screens); }
            catch (Miss) { }
        }
        return Sees && j.Looks < Most(j, shot) && WantsPicture(miss.Text) ? new Step.See(j.Canvas is { Whole: true }) : null;
    }

    /// <summary>How every miss ends that a new picture mends.</summary>
    private static bool WantsPicture(string miss) => miss.EndsWith(" Use see first.", StringComparison.Ordinal) || miss.EndsWith(" Use see again.", StringComparison.Ordinal);

    /// <summary>The words need the picture. "Back to the invoice" only says where to go.</summary>
    private bool AsksPicture(string words) => Sees && Lanes.Looks(words) && Going.Of(words) is not { Back: true };

    /// <summary>A picture that the AI did not ask for shows no window that can hold a token. Which one is in front is only known now.</summary>
    private static bool MayShow(Shot shot, List<string> written) => written.Exists(l => Step.Parse(l) is Step.See) || !(shot.Blocked || Secret(shot.Front));

    /// <summary>The turn did nothing but look, and what it was given did not help. In the call of 25 December the next one asked for a picture then, five times of nine.</summary>
    private bool Lost(Job j, Shot shot, List<string> written) => Sees && written is [var only] && Step.Parse(only) is Step.Look && j.Looks < Most(j, shot) && shot.Front.Hwnd != 0;
}
