using Onyx.Core;

namespace Onyx.App;

/// <summary>What the owner has in front of them besides the controls, for one turn. All of it except <paramref name="Now"/> is untrusted screen text.</summary>
/// <param name="Now">Date and time, as the AI reads it.</param>
/// <param name="Field">The box with the keyboard. Null for passwords, password apps and apps that run code.</param>
/// <param name="Near">Words of the request that sound like a name, one line each.</param>
/// <param name="Pointing">The thing under the pointer, when the words point at something.</param>
/// <param name="Text">The window's text, for requests to read, sum up or translate it.</param>
internal sealed record Seen(string Title = "", string Now = "", Field? Field = null, string? Selection = null, IReadOnlyList<string>? Near = null,
                            string Pointing = "", IReadOnlyList<string>? Text = null);

/// <summary>What goes with the owner's words, so "make it shorter" and "reply to him" need no extra round.</summary>
internal sealed partial class Engine
{
    private sealed partial class Job
    {
        /// <summary>What was under the pointer when the owner spoke. After the first round the pointer may be where Onyx clicked.</summary>
        public string Pointed = "";
        /// <summary>For the log: the first turn wanted the window's text, and whether it came in time.</summary>
        public bool TextAsked;
        public bool? TextGiven;
    }

    /// <summary>Where Onyx's own last click left the pointer. Until the owner moves it, it does not show what they mean.</summary>
    internal PointD? Clicked { get; set; }

    /// <summary>One slow part must not cost the others: <see cref="Around"/> waits 400 ms for all of them.</summary>
    private const int PartMs = 300;

    /// <summary>Reads it on worker threads, beside the scan.</summary>
    private async Task<Seen> Notice(Job j, Front front)
    {
        var seen = await InFront(j, front);
        return seen with { Now = Core.Sees.Now(DateTime.Now), Near = Near(j, seen) };
    }

    /// <summary>Its text only goes to the AI when that asks for it. Keys and tokens stand in terminals and code, and a terminal's title is often the command that runs.</summary>
    private static bool Secret(Front front) => Safety.IsPasswordApp(front.Name) || Safety.IsPasswordApp(front.Exe) || Safety.RunsCode(front.Exe);

    private async Task<Seen> InFront(Job j, Front front)
    {
        if (front.Hwnd == 0 || Secret(front)) return new Seen();
        var seen = new Seen(desk.Title(front.Hwnd));
        var first = j.Mark.Rounds == 0;
        var pointer = desk.Pointer;
        var field = Part(() => desk.Field(front), j.Token);
        var selection = Part(() => desk.Selection(front), j.Token);
        // Windows may round the place of a click.
        var ours = Clicked is { } c && Math.Abs(pointer.X - c.X) <= 2 && Math.Abs(pointer.Y - c.Y) <= 2;
        var under = first && !ours && OpenTalk.Points(j.Text) ? Part(() => desk.Under(pointer, front), j.Token) : null;
        var text = first && (Core.Sees.Reads(j.Text) || (ChatOpen(seen.Title) && InChats(j))) ? Part(() => desk.Words(front), j.Token) : null;
        if (under is not null && await under is { Role: not "password", Label.Length: > 0 } at)
            // Only a fact: "that" is not always a thing, and the mouse may just rest there.
            j.Pointed = $"Under the pointer when the owner spoke (untrusted): {at.Role} {Prompt.Quote(at.Label, 120)}";
        seen = seen with { Pointing = j.Pointed, Text = text is null ? null : await text };
        var box = await field;
        return box is { Password: true } ? seen : seen with { Field = box, Selection = await selection };
    }

    /// <summary>One read of the screen. Late or failed, the turn goes without that part.</summary>
    internal static async Task<T?> Part<T>(Func<T?> read, CancellationToken token) where T : class
    {
        try { return await Task.Run(read, token).WaitAsync(TimeSpan.FromMilliseconds(PartMs), token); }
        catch (TimeoutException) { return null; }
        catch (Exception e) when (e is not OperationCanceledException) { Native.Log("notice", e); return null; }
    }

    /// <param name="targets">The controls, once they are read.</param>
    private List<string> Near(Job j, Seen seen, IReadOnlyList<Target>? targets = null) =>
        // Buttons and menus hold words of the app, not names.
        Core.Sees.Near(j.Text, settings.Words, (targets ?? Array.Empty<Target>()).Where(t => t.Role is "row" or "listitem" or "treeitem" or "link" or "tab").Select(t => t.Label)
            .Append(seen.Title).Append(seen.Field?.Label ?? "").Concat(j.Listed?.Windows.Select(w => w.Title) ?? Array.Empty<string>()))
            .Concat(Called().In(j.Text).Select(k => Core.Known.Line(k.Words, k.Who))).Concat(meant.Where(m => Asked.Says(j.Text, m.Said)).Select(m => $"Heard \"{m.Said}\"; in {m.App} that is \"{m.Whose}\"")).ToList();
}
