using System.IO;
using System.Windows.Threading;
using Onyx.Core;

namespace Onyx.App;

/// <summary>The opening of the dashboard, what stands under Communications besides the talk, and the controls that are new there.</summary>
internal sealed partial class Main
{
    /// <summary>The dashboard is still being built up.</summary>
    private bool opens;

    /// <summary>
    /// At the start of Onyx: the dashboard builds itself up, and when it stands the voice says hello. Where nothing moves, and with the greeting switched
    /// off, it opens as it always did.
    /// </summary>
    private async void Open()
    {
        // Before the dashboard shows, which may fill the screen itself.
        var covered = Hello.Covered();
        if (!Settings.Greets || covered || !Deck.Plays) { Greet(); OpenDeck(); Tells("Onyx online"); return; }
        using var end = new CancellationTokenSource();
        try
        {
            opens = true;
            var quiet = Hello.Repeated() || !Settings.Speak;
            OpenDeck();
            if (deck?.Opening() is not { } built) return;
            var wav = !quiet && voice is not null && speaker is { } loud ? Task.Run(() => loud.Greeting(Settings.Voice, () => OtherSound.Busy(Settings.MicDevice), end.Token)) : Task.FromResult<byte[]?>(null);
            await built;
            // A voice that has to be made first may take longer. It is not waited for long.
            if (await Task.WhenAny(wav, Task.Delay(1500)) != wav || Taken) { end.Cancel(); return; }
            if (await wav is not { } sound || voice is not { } says) return;
            var saying = says.Greet(cut => speaker!.Greet(sound, cut), end.Token);
            while (!saying.IsCompleted) { if (Taken) end.Cancel(); await Task.WhenAny(saying, Task.Delay(50)); }
            await saying;
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Native.Log("opening", e); }
        finally { opens = false; Tells("Onyx online"); }
    }
    /// <summary>The owner wants something already, so nothing is said into it.</summary>
    private bool Taken => talkTimer is not null || talkShown || Engine.Running || Engine.Listening || hands is { Talking: true } || ask is { IsVisible: true };

    // ---- communications ------------------------------------------------------------------------------------------

    private readonly List<(DateTime At, string Text)> news = new();
    /// <summary>What Onyx itself did or was told to be, the newest last: the lines SYS under Communications.</summary>
    internal IReadOnlyList<(DateTime At, string Text)> News => news;
    internal void Tells(string what)
    {
        news.Add((DateTime.Now, what));
        if (news.Count > 40) news.RemoveAt(0);
        deck?.Refresh();
    }

    // ---- the controls --------------------------------------------------------------------------------------------

    /// <summary>Why the last file was not loaded. Null: it was, or there was none.</summary>
    internal string? FileTrouble { get; private set; }

    /// <summary>Loads a file for the next requests, or takes it away again (null).</summary>
    internal async Task Attach(string? path)
    {
        var was = Engine.FileLoaded;
        var no = await Engine.Load(path);
        FileTrouble = no is null ? null : $"Not loaded: {no}.";
        Tells(no is not null ? $"{Path.GetFileName(path)} was not loaded: {no}" : path is not null ? $"File loaded: {Path.GetFileName(path)}" : $"File taken away: {Path.GetFileName(was?.Path ?? "")}");
    }

    /// <summary>As if the owner had said the name.</summary>
    internal void WakeNow()
    {
        SetMuted(false, "Wake now");
        if (Settings.OpenMic) hands?.Wake();
    }

    /// <summary>Once each morning, when the owner sits there and nothing else is going on.</summary>
    private void Brief()
    {
        var now = DateTime.Now;
        if (!Settings.Brief || now.Hour is < 5 or >= 12 || Settings.Briefed == Day(now) || !ready || locked || asleep || !Engine.OwnerHere || Taken || voice is { Free: false } || Engine.Question is not null) return;
        Settings.Briefed = Day(now);
        Settings.Save();
        Engine.Say(Engine.Brief(now, Engine.Reminders));
        Tells("Morning brief told");
    }
    private static string Day(DateTime of) => of.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
