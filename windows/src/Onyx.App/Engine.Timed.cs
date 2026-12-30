using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Onyx.Core;

namespace Onyx.App;

/// <summary>"In two minutes say: Hey, where are you?" and "remind me every day at nine": words that Onyx says by itself when their time has come.</summary>
internal sealed partial class Engine
{
    /// <summary>One of them.</summary>
    /// <param name="Due">By the clock on the wall, for a time that was named and for the disk.</param>
    /// <param name="Tick">In <see cref="Environment.TickCount64"/>, for "in two minutes": it goes on while the PC sleeps, and nobody can set it. Null: <paramref name="Due"/> counts.</param>
    internal sealed record Reminder(string Text, DateTime Due, bool Daily, [property: System.Text.Json.Serialization.JsonIgnore] long? Tick = null)
    {
        public long Left => Tick is { } at ? at - Environment.TickCount64 : (long)(Due - DateTime.Now).TotalMilliseconds;
        /// <summary>"every day at 07:30", "on Sunday 27 December 09:00".</summary>
        public string When => (Daily ? "every day at " : "on ") + Due.ToString(Daily ? "HH:mm" : "dddd d MMMM HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>What waits, in the order it was asked for.</summary>
    private readonly List<Reminder> timed = new();
    /// <summary>One that is due sooner is not worth the disk. And "stop" in the room means only what comes this soon.</summary>
    private const int KeptMs = 60_000, SoonMs = 300_000;
    /// <summary>One that came due while Onyx was off is still told for so long.</summary>
    private static readonly TimeSpan Overdue = TimeSpan.FromHours(12);
    private static string TimedFile => Path.Combine(Settings.LocalFolder, "memory", "reminders.bin");

    /// <summary>Nobody can hear it now: the PC is locked or asleep, or Onyx has no voice yet. A reminder waits for that.</summary>
    public Func<bool> Nobody { get; set; } = () => false;

    /// <summary>What <see cref="Told"/> tells just now has its time: it is not dropped for something newer or because somebody talks.</summary>
    public bool OnTime { get; private set; }

    /// <summary>What Onyx will say by itself, the next one first.</summary>
    public IReadOnlyList<(string Text, DateTime Due, bool Daily)> Reminders => timed.OrderBy(t => t.Left).Select(t => (t.Text, t.Tick is null ? t.Due : DateTime.Now.AddMilliseconds(t.Left), t.Daily)).ToList();

    private IReadOnlyList<(string Text, int Seconds)> Pending() => timed.Where(t => t.Tick is not null).Select(t => (t.Text, (int)Math.Max(0, t.Left / 1000))).ToList();
    private IReadOnlyList<(string Text, string When)> Planned() => timed.Where(t => t.Tick is null).Select(t => (t.Text, t.When)).ToList();

    private string Time(Job j, Step.Timed step)
    {
        if (step.Seconds == 0)
        {
            // Without its words the short ones go. What has a day goes only when none of those is there, and what comes every day never does.
            var brief = timed.Exists(t => t.Tick is not null);
            var gone = timed.RemoveAll(t => step.Text.Length == 0 ? (brief ? t.Tick is not null : !t.Daily) : string.Equals(t.Text, step.Text, StringComparison.OrdinalIgnoreCase));
            KeepTimed();
            return gone == 0 ? "nothing like that waits" : timed.Count == 0 ? "nothing waits to be said any more" : $"dropped {gone}, {timed.Count} still wait";
        }
        Reminder one;
        if (step.At is { } at)
        {
            var due = step.Daily ? Following(at.TimeOfDay, DateTime.Now) : at;
            if (due <= DateTime.Now) return $"not planned: {due.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} is over";
            one = new(step.Text, due, step.Daily);
        }
        else
        {
            // The time runs from the owner's last word and not from the answer of the AI. A wish that was added later has no such moment.
            var wait = step.Seconds * 1000L - (j.Added.Count == 0 ? j.Since(Stopwatch.GetTimestamp())!.Value : 0);
            one = new(step.Text, DateTime.Now.AddMilliseconds(wait), false, Environment.TickCount64 + wait);
        }
        timed.Add(one);
        KeepTimed();
        SayInTime(one);
        return $"{Prompt.Quote(step.Text, 200)} will be said by itself, " + (step.At is null ? $"{step.Seconds} seconds after the owner's words" : one.When);
    }

    /// <summary>The next time the clock shows this.</summary>
    internal static DateTime Following(TimeSpan time, DateTime now) => now.Date + time is var today && today > now ? today : now.Date.AddDays(1) + time;

    private async void SayInTime(Reminder one)
    {
        try
        {
            // In short waits: the clock on the wall can be set, and a long one ends late after the PC slept.
            while (one.Left is > 0 and var left) { await Task.Delay((int)Math.Min(left, 30_000)); if (!timed.Contains(one)) return; }
            // Not into the owner's words while the key is down, and not between a question and its answer. One that nobody answers must not cost them the reminder.
            async Task Gap() { for (var waits = Stopwatch.StartNew(); timed.Contains(one) && (Listening || Question is not null && waits.ElapsedMilliseconds < limits.AskedMs);) await Task.Delay(40); }
            await Gap();
            while (timed.Contains(one) && Nobody()) { await Task.Delay(300); await Gap(); }
            if (!timed.Remove(one)) return;
            if (one.Daily)
            {
                // After its own time at least: a wait can end a moment early, and the clock can be set back.
                var next = one with { Due = Following(one.Due.TimeOfDay, DateTime.Now > one.Due ? DateTime.Now : one.Due) };
                timed.Add(next);
                SayInTime(next);
            }
            KeepTimed();
            // The PC slept through it: what is only for every day comes again tomorrow.
            if (one.Daily && one.Left < -Overdue.TotalMilliseconds) return;
            // Nor is a yes after it for an older step or draft.
            (this.left, reportedAt) = (null, clock.ElapsedMilliseconds);
            OnTime = true;
            try { Say(one.Text); } finally { OnTime = false; }
            Changed?.Invoke();
            await AsksAgain(one.Text);
        }
        catch (Exception e) { Native.Log("reminder", e); }
    }

    /// <summary>What was last told over an open question, and that question. A yes can be meant for this until the question is told again.</summary>
    private (string Told, string? Question) over;

    /// <summary>This was told over a question that nobody answered. The question comes again when there was time to read it.</summary>
    private async Task AsksAgain(string told)
    {
        if (Question is null) return;
        over = (told, Asking);
        await Task.Delay(ReadMs(told));
        // Something newer was told over it and asks again when its own time is over.
        if (ReferenceEquals(over.Told, told) && toldLast != Asking) AskNext();
    }

    /// <summary>Encrypted for the owner's Windows account, as what they said is.</summary>
    private void KeepTimed()
    {
        try
        {
            var all = timed.Where(t => t.Tick is null || t.Left >= KeptMs).ToList();
            if (all.Count == 0) { File.Delete(TimedFile); return; }
            File.WriteAllBytes(TimedFile + ".tmp", ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(all), null, DataProtectionScope.CurrentUser));
            File.Move(TimedFile + ".tmp", TimedFile, true);
        }
        catch (DirectoryNotFoundException) when (timed.Count == 0) { }
        catch (DirectoryNotFoundException) { Directory.CreateDirectory(Path.GetDirectoryName(TimedFile)!); KeepTimed(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { Native.Log("reminders", e); }
    }

    /// <summary>What was asked for before the last end of Onyx. Once, at the start.</summary>
    public void Recalls()
    {
        List<Reminder> all;
        try { all = File.Exists(TimedFile) ? JsonSerializer.Deserialize<List<Reminder>>(ProtectedData.Unprotect(File.ReadAllBytes(TimedFile), null, DataProtectionScope.CurrentUser)) ?? new() : new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException) { Native.Log("reminders", e); return; }
        foreach (var t in all.Where(t => t.Text is { Length: > 0 }))
        {
            if (!t.Daily && DateTime.Now - t.Due > Overdue) continue;
            var one = t.Daily && t.Due <= DateTime.Now ? t with { Due = Following(t.Due.TimeOfDay, DateTime.Now) } : t;
            timed.Add(one);
            SayInTime(one);
        }
        KeepTimed();
    }

    /// <summary>The owner used the keyboard or the mouse a moment ago.</summary>
    public bool OwnerHere => desk.IdleMs < 60_000;

    /// <summary>What the morning brief says: the day, and what is planned for it.</summary>
    internal static string Brief(DateTime now, IReadOnlyList<(string Text, DateTime Due, bool Daily)> planned)
    {
        var today = planned.Where(p => p.Due.Date == now.Date && p.Due > now).OrderBy(p => p.Due).ToList();
        static string One((string Text, DateTime Due, bool Daily) p) => $"at {p.Due.ToString("HH:mm", CultureInfo.InvariantCulture)}, {p.Text.TrimEnd('.', '!', ' ')}";
        return $"Good morning. It is {now.ToString("dddd, d MMMM", CultureInfo.InvariantCulture)}. "
            + (today.Count == 0 ? "Nothing is planned for today." : $"Planned for today: {string.Join("; ", today.Take(5).Select(One))}{(today.Count > 5 ? $"; and {today.Count - 5} more" : "")}.");
    }

    /// <summary>"Stop" and "cancel that", when nothing else is there to be stopped. The owner hears it, for they may only have meant the voice.</summary>
    private bool Unsaid(Said said)
    {
        if (Running || Question is not null || (!said.Sure && said.Near != Nearby.Quiet)) return false;
        // Only what comes in a moment: a "stop" must not cost them the reminder for tomorrow.
        if (timed.RemoveAll(t => t.Tick is not null && t.Left < SoonMs) == 0) return false;
        KeepTimed();
        Say("OK, I won't say it.");
        return true;
    }
}
