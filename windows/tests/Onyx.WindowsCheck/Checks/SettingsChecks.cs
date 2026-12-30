using System.IO;
using System.Net.Http;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>What a settings file may hold, and which words start which mode of this program.</summary>
internal sealed class SettingsChecks : ICheck
{
    public string Name => "settings";

    public async Task Run(Headless on, string folder)
    {
        static Settings Load(string json)
        {
            Directory.CreateDirectory(Settings.Folder);
            File.WriteAllText(Path.Combine(Settings.Folder, "settings.json"), json);
            return Settings.Load();
        }

        static string At(string end = "") => Path.Combine(Settings.Folder, "settings.json" + end);

        await on.Story("a new owner starts with these settings", () =>
        {
            var s = Settings.Load();
            Expect(Settings.Folder.StartsWith(folder, StringComparison.Ordinal) && Settings.LocalFolder.StartsWith(folder, StringComparison.Ordinal), "the folder is not the temporary one");
            Expect(s is { OpenMic: false, Speak: true, Pictures: true, Theme: "dark", DictateKey: "", Words.Count: 0 } && s.Model.Kind == ModelKind.Claude, "wrong defaults");
            return Task.CompletedTask;
        });

        await on.Story("a shelf is the folder that is there, and never nothing", () =>
        {
            var home = Path.Combine(folder, "home");
            string Desk(string named) => Path.GetRelativePath(home, Settings.Shelf(named, "Desktop", home));
            Expect(Desk("") == "Desktop", "none is there: " + Desk(""));
            Directory.CreateDirectory(Path.Combine(home, "Desktop")); Directory.CreateDirectory(Path.Combine(home, "OneDrive", "Desktop")); Directory.CreateDirectory(Path.Combine(home, "Elsewhere"));
            Expect(Desk("") == Path.Combine("OneDrive", "Desktop"), "Windows names none: " + Desk(""));
            Expect(Desk(Path.Combine(home, "gone")) == Path.Combine("OneDrive", "Desktop"), "the one it names is gone");
            Expect(Desk(Path.Combine(home, "Elsewhere")) == "Elsewhere", "the one it names");
            Expect(Path.IsPathFullyQualified(Settings.Shelf("", "Desktop", "")), "without a home: " + Settings.Shelf("", "Desktop", ""));
            return Task.CompletedTask;
        });

        await on.Story("“open my desktop” finds the folder of this PC, also where OneDrive moved it", async () =>
        {
            var apps = await Apps.LoadAsync();
            foreach (var name in new[] { "desktop", "documents", "downloads" })
                Expect(apps.Find(name) is { Exact: true, Entry: { Kind: "folder", Target: var at } } && Directory.Exists(at), $"{name}: {apps.Find(name)}");
        });

        await on.Story("an older file loads, and the switches that are gone are ignored", () =>
        {
            foreach (var old in new[] { "true", "false" })
                Expect(Load($$"""{"asks":{{old}},"nameOnly":{{old}},"analytics":{{old}},"standby":{{old}},"checkUpdates":{{old}},"theme":"light"}""") is { Theme: "light", Speak: true, OpenMic: false }, "the old file did not load");
            return Task.CompletedTask;
        });

        await on.Story("pictures are switched on once in an older file, and after that the owner's choice stays", () =>
        {
            var s = Load("""{"pictures":false,"theme":"light"}""");
            Expect(s.Pictures, "the old file keeps pictures off");
            Expect(File.ReadAllText(Path.Combine(Settings.Folder, "settings.json")).Contains("\"picturesSet\": true"), "it was not saved");
            s.Pictures = false; s.Save();
            Expect(Settings.Load() is { Pictures: false, Theme: "light" }, "the owner switched them off, and they came back");
            Expect(!Load("""{"pictures":false,"picturesSet":true}""").Pictures, "a file that has the choice");
            // Someone new, who never had an old file.
            new Settings { Pictures = false }.Save();
            Expect(!Settings.Load().Pictures, "a new owner's choice");
            return Task.CompletedTask;
        });

        await on.Story("wrong values are put right", () =>
        {
            var other = Desktop.TalkKeys.First(k => k.Id != Desktop.DefaultTalkKey).Id;
            Expect(Load("""{"theme":"pink","dictateKey":"banana"}""") is { Theme: "dark", DictateKey: "" }, "theme or key");
            Expect(Load("""{"theme":"light"}""").Theme == "light", "light");
            Expect(Load($$"""{"dictateKey":"{{other}}"}""").DictateKey == other, "a good dictation key was dropped");
            Expect(Load($$"""{"hotkey":"{{other}}","dictateKey":"{{other}}"}""").DictateKey == "", "one key for two jobs");
            Same(new[] { "Maiz", new string('x', 40) }, Load($$"""{"words":["  Maiz ","maiz","",null,"{{new string('x', 60)}}"]}""").Words, "words");
            Expect(Load("""{"words":null}""").Words.Count == 0, "null words");
            Expect(Known.Clean(Enumerable.Range(0, 300).Select(i => "w" + i)).Count == 200, "more than 200 words");
            return Task.CompletedTask;
        });

        await on.Story("speech uses the best engine there is until the owner chooses one", () =>
        {
            Expect(Settings.Choose("", true) == SpeechEngine.Cohere && Settings.Choose("", false) == SpeechEngine.Parakeet, "nothing chosen");
            Expect(Settings.Choose("parakeet", true) == SpeechEngine.Parakeet && Settings.Choose("whisper", true) == SpeechEngine.Whisper, "a choice was changed");
            // No model is installed in this folder.
            Expect(new Settings().Preferred == SpeechEngine.Parakeet && Load("""{"engine":"banana"}""").Preferred == SpeechEngine.Parakeet, "a new owner, or a wrong value");
            Expect(Load("""{"engine":"whisper"}""").Preferred == SpeechEngine.Whisper, "the choice in the file");
            return Task.CompletedTask;
        });

        await on.Story("settings are kept", () =>
        {
            new Settings { OpenMic = true, Speak = false, Theme = "light", Words = ["Maiz"], Model = new ModelChoice(ModelKind.Local) }.Save();
            var s = Settings.Load();
            Expect(s is { OpenMic: true, Speak: false, Theme: "light" } && s.Words is ["Maiz"] && s.Model.Kind == ModelKind.Local, "something was lost");
            return Task.CompletedTask;
        });

        await on.Story("a damaged file is kept beside the new one", () =>
        {
            const string half = """{"theme":"dark","words":["Maiz" """;
            // As an older version left it, which kept no second one.
            File.Delete(At(".bak"));
            Expect(Load(half).Words.Count == 0, "a damaged file was read");
            new Settings().Save();
            var kept = At(".damaged");
            Expect(File.Exists(kept) && File.ReadAllText(kept) == half, "what the owner chose is gone");
            return Task.CompletedTask;
        });

        await on.Story("after a power cut that left the file empty or full of nothing, what the owner chose is still there, and what they deleted is not", () =>
        {
            foreach (var bad in new[] { "", "null", new string('\0', 900) })
            {
                var s = new Settings { Welcomed = true, Theme = "light" };
                s.AddRule("Answer in English"); s.AddFact("My car is parked at B2"); s.AddFact("The spare key is with Torvenko");
                s.DropFact("My car is parked at B2");
                Same(File.ReadAllText(At()), File.ReadAllText(At(".bak")), "the second one");
                Expect(Load(bad) is { Welcomed: true, Theme: "light", Rules: ["Answer in English"], Facts: ["The spare key is with Torvenko"] }, $"“{bad.Trim('\0')}”: something was lost");
                Expect(!Settings.CopiesWithSecrets().Contains(At(".bak")), "the owner is asked to delete it");
            }
            return Task.CompletedTask;
        });

        await on.Story("a file that another program holds at the start is waited for, and never written over unread", async () =>
        {
            void Good() => Load("""{"theme":"light","picturesSet":true,"words":["Maiz"]}""").Save();
            FileStream Hold() => new(At(), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Good();
            var held = Hold();
            var free = Task.Run(async () => { await Task.Delay(400); held.Dispose(); });
            Expect(Settings.Load().Words is ["Maiz"], "it did not wait");
            await free;
            using (Hold()) Expect(Settings.Load().Words is ["Maiz"], "the second one was not taken");
            // Neither can be read: it runs on what is usual, and the first save keeps what is there.
            File.Delete(At(".bak"));
            Settings s;
            using (Hold()) { s = Settings.Load(); Expect(s.Words.Count == 0, "read all the same"); s.Save(); Expect(s.Trouble is not null, "it says that it was saved"); }
            File.Delete(At(".damaged"));
            s.Save();
            Expect(s.Trouble is null && File.ReadAllText(At(".damaged")).Contains("Maiz"), "what the owner chose is gone");
        });

        await on.Story("Onyx that is started again while it still ends waits for that, and starts; while it runs it only shows itself", async () =>
        {
            var (name, shown) = ("Local\\Onyx check " + Guid.NewGuid(), 0);
            using var ends = new ManualResetEventSlim();
            var ready = new TaskCompletionSource<Action>();
            // The first one has the mutex on its own thread, as the app has, and gives it up only by ending.
            var first = new Thread(() =>
            {
                using var mutex = new Mutex(true, name);
                using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, name + " show");
                ready.SetResult(Onyx.App.Program.Listen(signal, () => Interlocked.Increment(ref shown)));
                ends.Wait();
            });
            first.Start();
            var leave = await ready.Task;
            async Task<bool> Second(double patience)
            {
                var got = new TaskCompletionSource<bool>();
                new Thread(() => { using var mutex = new Mutex(true, name, out var alone); got.SetResult(alone || !Onyx.App.Program.Shown(mutex, name + " show", TimeSpan.FromSeconds(patience))); }).Start();
                return await got.Task;
            }
            Expect(!await Second(10), "two run at once");
            for (var n = 0; n < 100 && shown == 0; n++) await Task.Delay(20);
            Expect(shown == 1, "it did not show itself");
            leave();
            await Task.Delay(200);
            Expect(!await Second(0.2), "it did not wait for its end");
            var next = Second(10);
            await Task.Delay(300);
            Expect(!next.IsCompleted, "it gave up at once, and then none runs");
            ends.Set();
            Expect(await next && shown == 1, "it did not start after the end of the other one");
        });

        await on.Story("a full disk is no trouble with the internet", () =>
        {
            Exception? full = null;
            using (var file = new FileStream(Path.Combine(folder, "large"), FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
                try { file.SetLength(new DriveInfo(folder).TotalSize * 2); } catch (IOException e) { full = e; }
            Expect(full is not null, "it fits");
            Expect(SpeechSetup.Why(full!).StartsWith("The disk is full", StringComparison.Ordinal), $"0x{full!.HResult:X}: {SpeechSetup.Why(full)}");
            Expect(SpeechSetup.Why(new IOException("reset")).Contains("internet") && SpeechSetup.Why(new HttpRequestException()).Contains("internet"), "the internet");
            return Task.CompletedTask;
        });

        await on.Story("a new name is kept once", () =>
        {
            var s = Load("""{"words":["Maiz"]}""");
            foreach (var name in new[] { " Khaled ", "maiz", "" }) s.Known.Add(name);
            Same(new[] { "Maiz", "Khaled" }, s.Words, "words");
            Same(s.Words, Settings.Load().Words, "saved words");
            return Task.CompletedTask;
        });

        await on.Story("what belongs to a name is saved with it by itself, and an older file with the words alone still loads", () =>
        {
            var s = Load("""{"words":["Maiz","Torvenko"]}""");
            s.Known.Call("Torvenko", "Habibi");
            s.Known.Learn("Maiz", "maze");
            var again = Settings.Load();
            Same(new[] { "Maiz", "Torvenko" }, again.Words, "words");
            Expect(again.Known.Find("habibi") is [{ Name: "Torvenko" }] && again.Known.Find("maze") is [{ Name: "Maiz" }], "what belongs to a name is lost");
            // The page of the settings knows only the spellings.
            again.Words = ["Maiz", "Lisbrand"];
            Expect(again.Known.Find("maze").Count == 1 && again.Known.Find("habibi").Count == 0, "the wrong ones went");
            Expect(Load("""{"known":[null,{"Name":null},{"Name":"Maiz","Called":null,"Misheard":[null,"maze"]}],"words":["Maiz"]}""").Known.Find("maze").Count == 1, "a file changed by hand");
            return Task.CompletedTask;
        });

        await on.Story("only --desktop uses the keyboard; no mode or a misspelt one does nothing", () =>
        {
            foreach (var bad in new[] { "", "--out x", "--desktp", "desktop", "--desktop --headless all", "--headless", "--headless --desktop", "--no-speech", "--desktop --out" })
                Expect(Program.Mode(bad.Split(' ', StringSplitOptions.RemoveEmptyEntries)) is null, $"“{bad}” starts something");
            Expect(Program.Mode(new[] { "--desktop", "--out", "x" }) == "--desktop" && Program.Mode(new[] { "--headless", "all", "--out", "x" }) == "--headless" && Program.Mode(new[] { "--own", "--brain" }) == "--own", "a right one was refused");
            return Task.CompletedTask;
        });
    }
}
