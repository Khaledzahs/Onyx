using System.IO;
using System.Runtime.InteropServices;
using Onyx.App;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

internal sealed partial class UiChecks
{
    internal sealed partial class Wiring
    {
        /// <summary>No check may open the owner's microphone or camera, whatever becomes of the made-up device.</summary>
        internal sealed class NoHardware : ICheck
        {
            public string Name => "hardware";

            /// <summary>Everything that opens a microphone: the start, the key, a reconnect, another default device, "Try again" and the end of mute.</summary>
            private static (string When, Action Do)[] Ways(App app)
            {
                var mic = (Mic)Get(app.Main, "mic")!;
                return
                [
                    ("Open Mic starts", () => Call(app.Main, "StartOpenMic")),
                    ("a key is held", () => mic.Begin()),
                    ("it reconnects", mic.Restart),
                    ("another default device", () => Call(mic, "Reopen")),
                    ("another chosen device", () => mic.DeviceId = "somewhere else " + Guid.NewGuid()),
                    ("Try again", app.Main.RetryMic),
                    ("mute ends", () => { mic.Shut = true; mic.Shut = false; }),
                ];
            }

            public async Task Run(Headless on, string folder)
            {
                await on.Story("without a made-up microphone every way to open one is refused before Windows is asked", () => Wired(Weather(), async app =>
                {
                    var (mic, was) = ((Mic)Get(app.Main, "mic")!, Hardware.Blocked);
                    mic.Source = null;
                    mic.PreRoll = true;
                    foreach (var (when, act) in Ways(app))
                    {
                        var before = Hardware.Blocked;
                        act();
                        await app.Until(() => Hardware.Blocked > before, when + ": nothing was refused");
                        Expect(Get(mic, "capture") is null && Get(mic, "device") is null && Get(mic, "enumerator") is null, when + ": it got as far as Windows");
                    }
                    mic.PreRoll = false;
                    Call(app.Main, "StopOpenMic");
                    await Task.Delay(300);
                    // These were meant.
                    Hardware.Blocked = was;
                }));

                await on.Story("a made-up microphone that fails is not replaced by the real one", () => Wired(Weather(), async app =>
                {
                    var (mic, was) = ((Mic)Get(app.Main, "mic")!, Hardware.Blocked);
                    app.Refuses = new COMException("gone", unchecked((int)0x88890004));
                    mic.PreRoll = true;
                    foreach (var (when, act) in Ways(app))
                    {
                        var before = app.Opened;
                        act();
                        await app.Until(() => app.Opened > before, when + ": the made-up one was not asked");
                        Expect(Get(mic, "device") is null && Get(mic, "enumerator") is null && Hardware.Blocked == was, when + ": it reached for the real one");
                    }
                }));

                await on.Story("the camera is refused too", async () =>
                {
                    var was = Hardware.Blocked;
                    using var sight = new Sight(new Settings());
                    await sight.Turn(true);
                    Expect(!sight.On && Hardware.Blocked == was + 1, $"on: {sight.On}, refused {Hardware.Blocked - was} times");
                    Hardware.Blocked = was;
                });

                await on.Story("a story that reaches for the real microphone fails, also when it noticed nothing", async () =>
                {
                    var was = Hardware.Blocked;
                    var inner = new Report(Directory.CreateDirectory(Path.Combine(folder, "inner")).FullName);
                    await new Headless(inner).Story("reaches", () => { using var mic = new Mic(); mic.Begin(); return Task.CompletedTask; });
                    Hardware.Blocked = was;
                    Expect(inner.Finish() == 1, "it passed");
                });
            }
        }
    }
}
