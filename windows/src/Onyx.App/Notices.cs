using System.Runtime.InteropServices;
using Onyx.Core;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;
using WinRT;

namespace Onyx.App;

/// <summary>Whether Windows lets Onyx see notifications and the owner wants to hear them. Unknown: it does not tell whether Do not disturb is on.</summary>
internal enum NoticeState { Open, Refused, Disturb, Unknown }

/// <summary>One notification of Windows.</summary>
/// <param name="Read">Its app and its first line. Only asked for when it is new.</param>
internal sealed record Notice(uint Id, Func<(string App, string Title)> Read);

/// <summary>Where notifications come from. It can only read, and no more may ever be added: nothing here opens, answers or removes one. The checks put made-up ones in its place.</summary>
internal interface INotices
{
    NoticeState State { get; }
    Task<IReadOnlyList<Notice>> Now();
}

/// <summary>
/// Tells new notifications aloud: who and which app. It is the least of all that Onyx says: it waits for a pause and is dropped when it is old. While it has to be
/// silent it does not even look, and nothing of that time is told later. What they say is not read, and the log gets only how many and from which app.
/// </summary>
internal sealed class Notices(INotices source, Settings settings, Func<bool> away, Func<bool> free, Func<string, Task> say)
{
    /// <summary>How often it looks, and while one waits, how often it looks for a pause. In milliseconds, as all here.</summary>
    private const int EveryMs = 2000, WaitMs = 250, PauseMs = 2000, MostMs = 60_000;
    /// <summary>All since it began to look. Null: the next look finds only old ones.</summary>
    private HashSet<uint>? seen;
    private readonly List<(string App, string Title, long At)> waiting = new();
    private long looked, busy;
    private bool failed;
    /// <summary>Why notifications are not told, for the settings. Null: they are.</summary>
    public string? Trouble { get; private set; }

    /// <summary>Goes on as long as Onyx runs, on the UI thread.</summary>
    public async Task Run() { while (true) { await Step(Environment.TickCount64); await Task.Delay(waiting.Count > 0 ? WaitMs : EveryMs); } }

    private bool Silent => !settings.Notices || !settings.Speak || away() || Hushed;
    private bool Hushed => settings.Rules.Contains(Standing.Quieter);

    internal async Task Step(long now)
    {
        try
        {
            if (Silent) { Rest(Hushed ? "Silent now, because you asked Onyx to be quiet. Say “Onyx, you can talk again”." : null); return; }
            if (now - looked >= EveryMs)
            {
                looked = now;
                if (!await Open()) return;
                var all = await Task.Run(source.Now);
                var fresh = seen is null ? new() : all.Where(n => !seen.Contains(n.Id)).ToList();
                (seen ??= new()).UnionWith(all.Select(n => n.Id));
                failed = false;
                if (fresh.Count > 0)
                {
                    if (waiting.Count == 0) busy = now;
                    var read = await Task.Run(() => fresh.Select(n => n.Read()).ToList());
                    waiting.AddRange(read.Where(n => !Known.Same(n.App, "Onyx")).Select(n => (n.App, n.Title, now)));
                }
            }
            if (waiting.RemoveAll(n => now - n.At > MostMs) is > 0 and var old) AppLog.Info("notice", $"{old} not told: too old");
            if (waiting.Count == 0) return;
            if (!free()) { busy = now; return; }
            // Do not disturb and the rest may have begun since the last look.
            if (now - busy < PauseMs || !await Open() || Silent || !free()) return;
            var told = waiting.Select(n => (n.App, n.Title)).ToList();
            waiting.Clear();
            AppLog.Info("notice", string.Join(", ", told.GroupBy(n => Noticed.App(n.App)).Select(a => $"{a.Count()} from {(a.Key.Length > 0 ? a.Key : "an app")}")));
            await say(Noticed.Say(told, settings.Known, Spelling.Word));
        }
        catch (Exception e)
        {
            // Only its kind: nobody knows what Windows writes into the text.
            if (!failed) AppLog.Info("notice", $"the list cannot be read: {e.GetType().Name} {e.HResult:x8}");
            failed = true;
            Rest(null);
        }
    }

    private async Task<bool> Open()
    {
        var state = await Task.Run(() => source.State);
        if (state == NoticeState.Open) { Trouble = null; return true; }
        Rest(state switch
        {
            NoticeState.Refused => "Windows does not let Onyx see them. Allow it in Windows Settings, Privacy & security, Notifications.",
            NoticeState.Disturb => "Silent now, because Do not disturb is on in Windows.",
            _ => "Silent, because Windows does not tell whether Do not disturb is on.",
        });
        return false;
    }

    private void Rest(string? why) { Trouble = why; seen = null; waiting.Clear(); }
}

/// <summary>
/// The notifications of this PC. An app without a package identity can read the list, but Windows refuses it the event for new ones (0x80070490), so
/// <see cref="Notices"/> looks again and again.
/// </summary>
// shortcut: Onyx never asks Windows for access, since programs like it have it already here; add RequestAccessAsync behind a button when a PC says "Unspecified".
internal sealed class WindowsNotices : INotices
{
    private readonly UserNotificationListener listener = UserNotificationListener.Current;
    private readonly ToastNotificationManagerForUser manager = ToastNotificationManager.GetDefault();

    public NoticeState State => listener.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed ? NoticeState.Refused
        : Mode(manager) switch { null => NoticeState.Unknown, 0 => NoticeState.Open, _ => NoticeState.Disturb };

    public async Task<IReadOnlyList<Notice>> Now() => (await listener.GetNotificationsAsync(NotificationKinds.Toast)).Select(n => new Notice(n.Id, () => Read(n))).ToList();

    private static (string App, string Title) Read(UserNotification n)
    {
        // One that is gone by now, or an app that Windows knows nothing of.
        static string Try(Func<string?> read) { try { return read() ?? ""; } catch (Exception) { return ""; } }
        return (Try(() => n.AppInfo?.DisplayInfo?.DisplayName), Try(() => n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric)?.GetTextElements().FirstOrDefault()?.Text));
    }

    /// <summary>IToastNotificationManagerForUser3 of windows.ui.notifications.h: the first of its own methods is get_NotificationMode. Windows 11 has it, and the SDK that Onyx is built with does not.</summary>
    internal static readonly Guid Modes = new("3efcb176-6cc1-56dc-973b-251f7aacb1c5");
    private const int FirstOwn = 6;
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Get(nint self, out int value);

    /// <summary>0: all notifications are shown. Else Do not disturb is on. Null: Windows does not tell.</summary>
    private static int? Mode(ToastNotificationManagerForUser manager)
    {
        if (((IWinRTObject)manager).NativeObject.TryAs(Modes, out nint own) != 0) return null;
        try { return Marshal.GetDelegateForFunctionPointer<Get>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(own), FirstOwn * nint.Size))(own, out var mode) == 0 ? mode : null; }
        finally { Marshal.Release(own); }
    }
}

internal sealed partial class Voice
{
    /// <summary>For the time since something was asked, in milliseconds.</summary>
    internal Func<long> Clock { get; init; } = () => Environment.TickCount64;
    /// <summary>After a question, and after "say do it", nothing else is said for so long.</summary>
    private const int AnswerMs = (int)(OpenMic.AnswerSeconds * 1000), DoItMs = 30_000;
    /// <summary>When something was last told or said, and whether it asks.</summary>
    private (long At, bool Asks) latest = (long.MinValue / 2, false);
    private CancellationTokenSource? aside;

    /// <summary>What sounded last was a notification.</summary>
    public bool Aside { get; private set; }

    /// <summary>Nobody speaks or is asked, and no answer is on its way.</summary>
    public bool Free => texts.Count == 0 && before.IsCompleted && !engine.Listening && !engine.Running && !engine.TheyTalk && engine.Question is null && !talking()
        && Clock() - latest.At >= (engine.Expecting ? DoItMs : latest.Asks ? AnswerMs : 0);

    private void Newer(Tell kind, string text) { latest = (Clock(), kind == Tell.Question || text.TrimEnd() is [.., '?' or '؟']); aside?.Cancel(); }
    private void Newer() { if (engine.TheyTalk) aside?.Cancel(); }
    private void Sounds((bool Now, string Last) now) { Aside = aside is not null; if (!now.Now && !Aside) latest.At = Clock(); speaking(now); }

    /// <summary>Says a notification. It is no answer: nothing shows it or counts it as told, and whatever comes after it cuts it.</summary>
    public async Task Notify(string text)
    {
        if (!settings.Speak || Spoken.For(text) is not var (words, language) || !speaker.Speaks(language)) return;
        var over = new TaskCompletionSource();
        before = over.Task;
        try
        {
            using var cut = aside = sounding = CancellationTokenSource.CreateLinkedTokenSource(all.Token);
            Sounds((true, words));
            try { await speaker.Say(words, language, cut.Token); }
            finally { sounding = null; Sounds((false, words)); aside = null; }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Native.Log("voice", e); }
        finally { over.SetResult(); }
    }
}

internal sealed partial class Main
{
    private Notices? notices;
    /// <summary><see cref="Notices.Trouble"/>.</summary>
    public string? NoticeTrouble => notices?.Trouble;

    /// <param name="source">The checks never give the real one.</param>
    private void StartNotices(INotices source)
    {
        if (voice is not { } says) return;
        notices = new(source, Settings, () => locked || asleep, () => says.Free && hands is not { Voiced: true }, says.Notify);
        _ = notices.Run();
    }
}
