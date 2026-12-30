using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// The lines of a talk between Onyx and Mega. They do not come through <see cref="Engine.Told"/>: there a newer text takes the place of an older one,
/// and here each line is said to its end, in its own voice.
/// </summary>
internal sealed partial class Voice
{
    /// <summary>The line before. The microphone can still hear its end while the next one begins.</summary>
    private string earlier = "";

    private void Talks() => (engine.Aloud, engine.Coming) = (Line, Coming);

    /// <summary>Null: Onyx speaks, with the voice of the settings.</summary>
    private string? Who(bool mega) => mega ? settings.Second : null;
    /// <summary>In a talk that voice is named too, so it is waited for as long as for Mega's. Nobody asked for anything, and another woman in between would be a third one.</summary>
    private string Of(bool mega) => Who(mega) ?? settings.Voice;

    /// <summary>A line of the talk waits for its turn or for its first sound, and what comes after it.</summary>
    private bool begins;
    private (string Text, bool Mega)? then;

    private void Coming(string text, bool mega)
    {
        then = null;
        if (text.Length == 0) { earlier = ""; speaker.Ahead("", "", null); return; }
        // The voice program makes one text at a time, and one that is broken off holds it up for seconds. So this waits until the line before is heard.
        if (begins) { then = (text, mega); return; }
        if (settings.Speak && Spoken.For(text) is var (words, language) && speaker.Speaks(language)) speaker.Ahead(words, language, Of(mega));
    }

    /// <summary>False: the owner cut in. It is cancelled when the talk ends or goes another way.</summary>
    private async Task<bool> Line(string text, bool mega, CancellationToken token)
    {
        if (!settings.Speak || Spoken.For(text) is not var (words, language) || !speaker.Speaks(language)) { await Task.Delay(Engine.ReadMs(text), token); return true; }
        var (turn, over) = (before, new TaskCompletionSource());
        // Called off while it waits, it is over before the text in front of it is.
        before = Task.WhenAll(turn, over.Task);
        texts.Add(text);
        begins = true;
        try
        {
            using var end = CancellationTokenSource.CreateLinkedTokenSource(token, all.Token);
            await turn.WaitAsync(end.Token);
            while (engine.Listening || talking()) await Task.Delay(LookMs, end.Token);
            using var cut = sounding = CancellationTokenSource.CreateLinkedTokenSource(end.Token);
            var both = earlier.Length == 0 ? words : $"{earlier} {words}";
            Sounds((true, both));
            try
            {
                var said = Say(words, language, cut.Token, Of(mega), mega);
                while (!said.IsCompleted && speaker.Loudness <= 0) await Task.WhenAny(said, Task.Delay(LookMs));
                begins = false;
                if (then is var (next, whose) && !cut.IsCancellationRequested) Coming(next, whose);
                await said;
                return true;
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { AppLog.Info("voice", "a line of the talk was cut: " + why); return false; }
            finally { sounding = null; earlier = words; Sounds((false, both)); }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return false; }
        finally { begins = false; texts.Remove(text); over.SetResult(); }
    }
}
