using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// Dictation: the words go into the box with the keyboard as they were said. No AI sees them, and nothing is ever pressed after them.
/// The requests that run go on: it has the floor only while it types.
/// </summary>
internal sealed partial class Engine
{
    /// <summary>The window the owner began to dictate in, and when, on <see cref="Environment.TickCount64"/>.</summary>
    private (nint Window, long At) dictates;

    /// <summary>The dictation key is held, and what is said will be typed.</summary>
    public void BeginDictation()
    {
        dictates = (owner, Environment.TickCount64);
        hide?.Cancel();
        Listening = true;
        Phase = Phase.Listening;
        Visible = true;
        Status = "Dictating";
        Changed?.Invoke();
    }

    public async Task Dictate(string words)
    {
        // A line break is Return and a tab moves on, so both become a space.
        var text = string.Join(' ', words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var generation = Generation;
        if (text.Length == 0) { End("I did not catch that. Try again."); return; }
        string? problem = null;
        Pass? pass = null;
        try
        {
            pass = await Floor(new Job(0, new Said(text)), dictates.Window, default);
            var front = await Theirs(pass);
            NotBlocked(front);
            var focus = (await Task.Run(() => desk.Focus(front)))?.Target;
            if (focus is not { } field || !(field.IsField || field.Role == "password")) throw new Miss("Click into a text field first.");
            // They are the owner's own words, so only what is never typed counts here.
            if (Safety.Check(new Step.Type(null, text), null, field, front.Exe) is Verdict.Deny no) throw new OnyxError(no.Text);
            await Unmoved(front, field, default);
            // Dictated words are the owner's own, and the hooks do not report them.
            touchedAt = clock.ElapsedMilliseconds;
            await desk.Type(text, () => { if (Generation != generation || !pass.Live) throw new TookOver(); Same(front); return Task.CompletedTask; }, () => Task.CompletedTask, default, new Pass(pass.Number, front.Hwnd));
        }
        // Or a stop, which has said so already: the generation is another one then.
        catch (TookOver) { problem = "You used the keyboard or mouse, so I stopped typing."; }
        catch (Exception e) when (e is Miss or OnyxError) { problem = e.Message; }
        catch (Exception e) { Native.Log("dictate", e); problem = "That did not work. Try again."; }
        finally { if (pass is not null) Free(pass); }
        if (Generation == generation) End(problem);

        void End(string? problem)
        {
            EndListening(problem);
            // A request that runs has the pill back by now, and the owner must still see that nothing was typed.
            if (problem is not null && Running) Finish(problem, failed: true);
        }
    }

    /// <summary>
    /// The window their words go into: the one they began in, or the one they went to since. A request may have brought its own to the
    /// front, and private words must not land there.
    /// </summary>
    private async Task<Front> Theirs(Pass pass)
    {
        var (window, at) = dictates;
        bool Here(out Front? front) => (front = desk.Front) is { } f && (f.Hwnd == window || (desk.Of(window) is { } own && f.Same(own)));
        if (Here(out var front) || window == 0 || (desk.Since(at).What & (His.Click | His.Switch)) != 0 || !desk.Exists(window)) return front ?? throw new Miss("Click into a text field first.");
        await Task.Run(() => desk.Raise(window, pass));
        return Here(out front) ? front! : throw new Miss("The app in front changed.");
    }
}
