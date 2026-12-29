using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using NAudio.CoreAudioApi;
using Onyx.Core;
using Windows.Media.Control;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Onyx.App;

internal partial interface IDesk
{
    /// <summary>What Windows can control: the players that its own media keys and flyout know.</summary>
    Task<IReadOnlyList<Player>> Players();
    /// <summary>The same player read again. Null: it is gone.</summary>
    Player? Now(Player p);
    /// <summary>Pause, Play, Next, Previous or Seek. False: the player did not take the order.</summary>
    Task<bool> Give(Player p, Play order, double at = 0);
    /// <summary>The volume of a program in percent, or with null that of the PC. Null: it makes no sound that Windows mixes.</summary>
    (double Level, bool Muted)? Loud(string? app);
    void Loud(string? app, double? level, bool muted);
    /// <summary>The page of results on YouTube for these words, or null when it does not come at once.</summary>
    Task<string?> Results(string words);
}

internal sealed partial class RealDesk
{
    /// <summary>The service of Windows that knows the players. A check puts one here that fails.</summary>
    internal Func<Task<GlobalSystemMediaTransportControlsSessionManager>> Ask = () => GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask();
    private Task<GlobalSystemMediaTransportControlsSessionManager>? media;

    public Task<IReadOnlyList<Player>> Players() => Task.Run<IReadOnlyList<Player>>(async () =>
    {
        var asked = media ??= Ask();
        try { return await Players(await Task.Run(async () => (await asked).GetSessions()).WaitAsync(TimeSpan.FromMilliseconds(1500))); }
        // It failed or hangs. The next order asks for it anew.
        catch { Interlocked.CompareExchange(ref media, null, asked); throw; }
    });

    internal static async Task<List<Player>> Players(IEnumerable<GlobalSystemMediaTransportControlsSession> sessions)
    {
        var found = new List<Player>();
        foreach (var s in sessions)
            try
            {
                var title = "";
                try { title = (await s.TryGetMediaPropertiesAsync().AsTask().WaitAsync(TimeSpan.FromMilliseconds(300))).Title ?? ""; }
                // Without a title it can still be the only one.
                catch (Exception e) when (e is TimeoutException or System.Runtime.InteropServices.COMException) { }
                found.Add(Read(s, title));
            }
            catch (Exception e) { Native.Log("player", e); }
        return found;
    }

    private static Player Read(GlobalSystemMediaTransportControlsSession s, string title)
    {
        var (state, time) = (s.GetPlaybackInfo(), s.GetTimelineProperties());
        var (playing, can) = (state.PlaybackStatus == Status.Playing, state.Controls);
        // The place is as old as its last change. While it plays, the time since then comes on top.
        var at = time.Position + (playing ? (DateTimeOffset.UtcNow - time.LastUpdatedTime) * (state.PlaybackRate ?? 1) : TimeSpan.Zero);
        var end = Math.Max(0, (time.EndTime - time.StartTime).TotalSeconds);
        return new(Media.Program(s.SourceAppUserModelId), title, playing, Math.Clamp((at - time.StartTime).TotalSeconds, 0, end), end, can.IsPlaybackPositionEnabled && end > 0, can.IsNextEnabled, can.IsPreviousEnabled) { Session = s };
    }

    public Player? Now(Player p)
    {
        try { return p.Session is GlobalSystemMediaTransportControlsSession s ? Read(s, p.Title) : null; }
        catch (Exception e) { Native.Log("player", e); return null; }
    }

    // Never TryTogglePlayPauseAsync: it starts what is paused.
    public Task<bool> Give(Player p, Play order, double at = 0) => Task.Run(async () => p.Session is GlobalSystemMediaTransportControlsSession s && await (order switch
    {
        Play.Pause => s.TryPauseAsync(),
        Play.Play => s.TryPlayAsync(),
        Play.Next => s.TrySkipNextAsync(),
        Play.Previous => s.TrySkipPreviousAsync(),
        Play.Seek => s.TryChangePlaybackPositionAsync((s.GetTimelineProperties().StartTime + TimeSpan.FromSeconds(at)).Ticks),
        _ => throw new ArgumentOutOfRangeException(nameof(order)),
    }));

    public (double Level, bool Muted)? Loud(string? app)
    {
        (double, bool)? found = null;
        if (app is null) Speakers(v => found = (Math.Round(v.MasterVolumeLevelScalar * 100), v.Mute));
        // The one that sounds now tells the volume.
        else Mixer(app, s => { if (found is null || s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive) found = (Math.Round(s.SimpleAudioVolume.Volume * 100), s.SimpleAudioVolume.Mute); });
        return found;
    }

    public void Loud(string? app, double? level, bool muted)
    {
        var to = (float)(Math.Clamp(level ?? 0, 0, 100) / 100);
        if (app is null) Speakers(v => { if (level is not null) v.MasterVolumeLevelScalar = to; v.Mute = muted; });
        else Mixer(app, s => { if (level is not null) s.SimpleAudioVolume.Volume = to; s.SimpleAudioVolume.Mute = muted; });
    }

    private static void Speakers(Action<AudioEndpointVolume> use)
    {
        using var devices = new MMDeviceEnumerator();
        if (devices.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var d)) using (d) use(d.AudioEndpointVolume);
    }

    /// <summary>Every sound of a program, on every device. The sound of a browser comes from a process of its own that has no window, so the program is what counts.</summary>
    private static void Mixer(string app, Action<AudioSessionControl> use)
    {
        using var devices = new MMDeviceEnumerator();
        foreach (var d in devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            using (d)
                try
                {
                    var sessions = d.AudioSessionManager.Sessions;
                    for (int i = 0; i < sessions.Count; i++)
                        if (!sessions[i].IsSystemSoundsSession && Native.ExePath((int)sessions[i].GetProcessID) is { } path && Media.Stem(Path.GetFileName(path)) == app) use(sessions[i]);
                }
                catch (System.Runtime.InteropServices.COMException e) { Native.Log("mixer", e); }
    }

    // No cookies and no login: only the words that were said go out, as they do in the address of the page.
    private static readonly HttpClient http = new(new SocketsHttpHandler { UseCookies = false, AutomaticDecompression = DecompressionMethods.All });

    public async Task<string?> Results(string words)
    {
        using var late = new CancellationTokenSource(2500);
        try
        {
            using var page = await http.GetStreamAsync(Sites.Url("youtube", words), late.Token);
            using var text = new StreamReader(page);
            var (read, part) = (new StringBuilder(), new char[1 << 16]);
            // The page is 2 MB, and the first result stands in the middle.
            while (read.Length < 8 << 20 && await text.ReadAsync(part, late.Token) is > 0 and var n)
            {
                var from = Math.Max(0, read.Length - 100);
                read.Append(part, 0, n);
                var last = read.ToString(from, read.Length - from);
                if (Media.FirstId(last) is not null) return last;
            }
            return null;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException) { return null; }
    }
}
