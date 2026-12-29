using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>
/// A real browser and a real sound, both silent and both started here. Edge has no window at all: on a hidden desktop, where the other checks
/// put theirs, Windows lists no player. Players and sounds of the owner are listed and never ordered.
/// </summary>
internal sealed class PlayerChecks : ICheck
{
    public string Name => "players";
    // It needs Edge and a sound device.
    public bool Alone => true;

    private static readonly string Film = $"Onyx check {Environment.ProcessId}";

    /// <summary>Ten minutes of silence.</summary>
    private static byte[] Silence()
    {
        using var made = new MemoryStream();
        using (var wav = new WaveFileWriter(new NAudio.Utils.IgnoreDisposeStream(made), new WaveFormat(8000, 16, 1))) wav.Write(new byte[8000 * 2 * 600]);
        return made.ToArray();
    }

    /// <summary>A page with a player, on this PC only. "/named" tells Windows its name as YouTube does, "/plain" does nothing for it.</summary>
    private static HttpListener Serve(int port)
    {
        var (sound, server) = (Silence(), new HttpListener());
        server.Prefixes.Add($"http://127.0.0.1:{port}/");
        server.Start();
        _ = Task.Run(async () =>
        {
            while (server.IsListening)
            {
                HttpListenerContext c;
                try { c = await server.GetContextAsync(); } catch (Exception) { return; }
                _ = Task.Run(() =>
                {
                    try
                    {
                        var r = c.Response;
                        byte[] body;
                        if (c.Request.Url!.AbsolutePath == "/sound.wav")
                        {
                            var (from, to) = (0, sound.Length - 1);
                            // Without parts of a file a browser cannot jump in it.
                            if (c.Request.Headers["Range"] is { } range)
                            {
                                var ends = range["bytes=".Length..].Split('-');
                                (from, to) = (int.Parse(ends[0]), ends[1].Length > 0 ? int.Parse(ends[1]) : to);
                                r.StatusCode = 206; r.AddHeader("Content-Range", $"bytes {from}-{to}/{sound.Length}");
                            }
                            (r.ContentType, body) = ("audio/wav", sound[from..(to + 1)]);
                            r.AddHeader("Accept-Ranges", "bytes");
                        }
                        else
                        {
                            var named = c.Request.Url.AbsolutePath == "/named";
                            (r.ContentType, body) = ("text/html", Encoding.UTF8.GetBytes($"<title>{Film}{(named ? " - YouTube" : "")}</title><video src=/sound.wav autoplay controls></video>"
                                + (named ? $"<script>navigator.mediaSession.metadata=new MediaMetadata({{title:'{Film}'}})</script>" : "")));
                        }
                        r.ContentLength64 = body.Length;
                        r.OutputStream.Write(body); r.Close();
                    }
                    catch (Exception e) when (e is HttpListenerException or IOException or InvalidOperationException) { }
                });
            }
        });
        return server;
    }

    public async Task Run(Headless on, string folder)
    {
        var edge = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe");
        foreach (var page in new[] { "named", "plain" })
            await on.Story($"Edge pauses, plays and goes to a time when it is told, and never twice (page “{page}”)", async () =>
            {
                Expect(File.Exists(edge), "no Edge on this PC");
                var port = 20000 + Environment.ProcessId % 20000 + (page == "plain" ? 1 : 0);
                using var server = Serve(port);
                var start = new ProcessStartInfo(edge) { UseShellExecute = false, RedirectStandardError = true };
                foreach (var a in new[] { "--headless=new", "--mute-audio", $"--user-data-dir={Path.Combine(folder, page)}", "--no-first-run", "--disable-sync", "--autoplay-policy=no-user-gesture-required", $"http://127.0.0.1:{port}/{page}" }) start.ArgumentList.Add(a);
                using var browser = Process.Start(start)!;
                browser.BeginErrorReadLine();
                try
                {
                    using var real = new RealDesk();
                    var title = Film;
                    async Task<Player?> Mine() => (await real.Players()).SingleOrDefault(p => p.Title == title);
                    var clock = Stopwatch.StartNew();
                    while (await Mine() is not { Playing: true, At: > 1 }) { Expect(clock.ElapsedMilliseconds < 20_000, "no player came"); await Task.Delay(50); }
                    var p = (await Mine())!;
                    Expect(p is { App: "msedge", Seeks: true, End: > 599 and < 601 }, $"{p.App}, seeks {p.Seeks}, ends at {p.End}");
                    // The place goes on by itself while nobody changes it.
                    var (was, since) = (real.Now(p)!.At, Stopwatch.StartNew());
                    await Task.Delay(1500);
                    Expect(Math.Abs(real.Now(p)!.At - was - since.Elapsed.TotalSeconds) < 0.3, $"from {was} to {real.Now(p)!.At} in {since.Elapsed.TotalSeconds}");

                    // Straight to the player, past the engine's own look at what it does: an order is no switch.
                    foreach (var order in new[] { Play.Pause, Play.Pause, Play.Play, Play.Play })
                    {
                        Expect(await real.Give(p, order), order + " was refused");
                        await Task.Delay(400);
                        Expect(real.Now(p)!.Playing == (order == Play.Play), $"after {order} it plays: {real.Now(p)!.Playing}");
                    }

                    var desk = new FakeDesk(new FakeWindow("Microsoft Edge", "msedge.exe", new Target("button", "Reload")) { Title = title + " - YouTube" + Pages.Edge }) { Real = (real, title) };
                    using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
                    var (took, done) = (new List<int>(), new List<int>());
                    async Task Say(string words, bool playing, double at)
                    {
                        var row = await LogRows.Say(rig, words, 0, t => new Times(t, t, t, t, t, true));
                        Expect(rig.Brain.Turns.Count == 0, $"“{words}” went to the AI; the pill says {string.Join(" | ", rig.Shown.TakeLast(2))}");
                        var now = real.Now(p)!;
                        Expect(now.Playing == playing && Math.Abs(now.At - at) < 2.5, $"“{words}”: plays {now.Playing} at {now.At:0.0}, wanted {playing} at {at}");
                        if (row.TryGetValue("acted_ms", out var ms) && ms.ValueKind == System.Text.Json.JsonValueKind.Number) { took.Add(ms.GetInt32()); done.Add(row.Number("done_ms")); }
                    }
                    for (int round = 0; round < 5; round++)
                    {
                        await Say("go to minute five", true, 300);
                        await Say("skip 30 seconds", true, 330);
                        await Say("another 30 seconds", true, 360);
                        await Say(page == "named" ? "pause the video on YouTube" : "pause the video", false, 360);
                        await Say("pause the video", false, 360);
                        await Say("go back a minute", false, 300);
                        await Say("resume the video", true, 300);
                    }
                    took.Sort(); done.Sort();
                    Console.WriteLine($"MEASURED Edge, {took.Count} orders: words to order median {took[took.Count / 2]} ms, most {took[^1]} ms; until the player shows it median {done[done.Count / 2]} ms, most {done[^1]} ms");
                }
                finally { browser.Kill(true); browser.WaitForExit(5000); }
            });

        await on.Story("a service that failed or never answers is asked again by the next order", async () =>
        {
            using var real = new RealDesk();
            var (ask, asked) = (real.Ask, 0);
            real.Ask = () => ++asked switch { 1 => Task.FromException<Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager>(new System.Runtime.InteropServices.COMException("down")), 2 => new TaskCompletionSource<Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager>().Task, _ => ask() };
            for (var n = 1; n < 3; n++)
            {
                var failed = false;
                try { await real.Players().WaitAsync(TimeSpan.FromSeconds(3)); } catch (Exception) { failed = true; }
                Expect(failed && asked == n, $"order {n}: failed {failed}, asked {asked} times");
            }
            var clock = Stopwatch.StartNew();
            await real.Players().WaitAsync(TimeSpan.FromSeconds(3));
            Console.WriteLine($"MEASURED list of players, first time: {clock.ElapsedMilliseconds} ms");
        });

        await on.Story("the volume of one program changes, and the PC's stays", async () =>
        {
            // It is this program's own sound, and silent.
            const string own = "onyx.windowscheck";
            using var real = new RealDesk();
            using var sound = new WasapiOut(AudioClientShareMode.Shared, 100);
            sound.Init(new SilenceProvider(new WaveFormat(48000, 2)));
            sound.Play();
            await Task.Delay(300);
            var pc = real.Loud(null);
            Expect(pc is { Level: >= 0 and <= 100 }, $"the PC: {pc}");
            var before = real.Loud(own) ?? throw new Unexpected("no sound of its own");
            try
            {
                var took = new List<double>();
                foreach (var level in new[] { 35.0, 10, 70, 20, 100 })
                {
                    var clock = Stopwatch.StartNew();
                    real.Loud(own, level, false);
                    took.Add(clock.Elapsed.TotalMilliseconds);
                    Same(new[] { (level, false) }, new[] { real.Loud(own)!.Value }, "its volume");
                }
                real.Loud(own, null, true);
                Same(new[] { (100.0, true) }, new[] { real.Loud(own)!.Value }, "muted");
                Same(new[] { pc }, new[] { real.Loud(null) }, "the PC");
                Expect(real.Loud("no such program") is null, "a program without a sound");
                took.Sort();
                Console.WriteLine($"MEASURED volume of a program, 5 times: median {took[2]:0} ms, most {took[^1]:0} ms");
            }
            finally { real.Loud(own, before.Level, before.Muted); }
        });
    }
}
