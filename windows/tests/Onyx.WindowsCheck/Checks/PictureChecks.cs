using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Text;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>The picture step in the engine, and what of Claude's SVG reaches the window.</summary>
internal sealed class PictureChecks : ICheck
{
    public string Name => "picture";

    private static FakeDesk Desk() => new(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")));

    public async Task Run(Headless on, string folder)
    {
        await on.Story("draw me a cat: one picture, no key and no click, and the AI hears what came of it", async () =>
        {
            var made = new List<Step.Picture>();
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(t => t.Has("made the picture") ? "say \"Here is your cat.\"\ndone" : "picture drawing square \"a ginger cat\"\nlook"));
            await rig.Do(e => e.Paint = (p, says, _) => { made.Add(p); says("Drawing it"); return Task.FromResult("made the picture"); });
            await rig.Say("draw me a cat");
            Same(new[] { new Step.Picture("drawing", "square", "a ginger cat") }, made, "pictures");
            Same(Array.Empty<string>(), rig.Desk.Did, "done on the PC");
            Expect(rig.Shown.Contains("Drawing it") && rig.Told is [.., var last] && last.Text == "Here is your cat.", $"shown: {string.Join(" | ", rig.Shown)}; told: {string.Join(" | ", rig.Told)}");
        });

        await on.Story("a picture that fails: the AI hears why and says so, and nothing else runs", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(t => t.Has("no graphics card") ? "say \"I could not paint that.\"\ndone" : "picture photo wide \"a fox\"\ntype 1 \"Text editor\" \"done\"\ndone"));
            await rig.Do(e => e.Paint = (_, _, _) => throw new Miss("no graphics card"));
            await rig.Say("paint me a fox");
            Same(Array.Empty<string>(), rig.Desk.Did, "done on the PC");
            Expect(rig.Told is [.., var last] && last.Text == "I could not paint that.", $"told: {string.Join(" | ", rig.Told)}");
        });

        const string Which = "Which style: oil painting, anime, watercolour, 3D or photo? Or shall I choose?";
        ScriptedBrain Asks() => new(t => t.Has("made the picture") ? "say \"Here is your cat.\"\ndone" : t.Has(Which) ? $"picture photo wide \"a beautiful cat, {t.Request}\"\nlook" : $"ask \"{Which}\"");

        await on.Story("no style: it asks once and the styles show; the spoken answer goes on with the cat and takes the cards away", async () =>
        {
            var made = new List<Step.Picture>(); var gone = false;
            using var rig = await Rig.Start(Desk(), Asks());
            await rig.Do(e => e.Paint = async (p, _, over) =>
            {
                made.Add(p);
                if (p.Kind != "styles") return "made the picture";
                try { await Task.Delay(-1, over); } finally { gone = true; }
                return "";
            });
            await rig.Say("draw a beautiful cat");
            Same(new[] { new Step.Picture("styles", "wide", Which) }, made, "shown with the question");
            Expect(await rig.Get(e => e.Question) == Which && !gone, "no open question, or the cards went at once");
            await rig.Say("the second one");
            Same(new[] { new Step.Picture("styles", "wide", Which), new Step.Picture("photo", "wide", "a beautiful cat, the second one") }, made, "pictures");
            Expect(gone && await rig.Get(e => e.Question) is null && rig.Brain.Turns.Count == 3 && rig.Told[^1].Text == "Here is your cat.", $"gone {gone}, {rig.Brain.Turns.Count} turns; told: {string.Join(" | ", rig.Told)}");
        });

        await on.Story("a click on any card answers like the voice, and what is no card answers nothing", async () =>
        {
            foreach (var pick in Easel.Style.Offered(Which).Select(s => s.Name).Append("draw a dog"))
            {
                var made = new List<Step.Picture>();
                using var rig = await Rig.Start(Desk(), Asks());
                await rig.Do(e => e.Paint = (p, _, _) => { made.Add(p); return Task.FromResult(p.Kind == "styles" ? pick : "made the picture"); });
                await rig.Say("draw a beautiful cat");
                if (pick == "draw a dog") { await Task.Delay(400); Expect(rig.Asked && made.Count == 1 && rig.Brain.Turns.Count == 1, $"{pick}: {made.Count} pictures, {rig.Brain.Turns.Count} turns"); continue; }
                for (int i = 0; i < 100 && made.Count < 2; i++) await Task.Delay(30);
                Expect(made.Count == 2 && made[1].Text == "a beautiful cat, " + pick, $"{pick}: {string.Join(" | ", made)}");
            }
        });

        await on.Story("the styles: in the order of the question, in Arabic too, never in another question; each has its sample and its way to be painted", () =>
        {
            string Names(string q) => string.Join(", ", Easel.Style.Offered(q).Select(s => s.Name));
            Expect(Names(Which) == "Oil painting, Anime, Watercolour, 3D, Photo", Names(Which));
            Expect(Names("أي ستايل للصورة: زيتي، أنمي، ألوان مائية، حبر لو واقعي؟ لو أختار أنا؟") == "Oil painting, Anime, Watercolour, Ink, Photo", Names("أي ستايل للصورة: زيتي، أنمي، ألوان مائية، حبر لو واقعي؟ لو أختار أنا؟"));
            Expect(Names("Which photo, the one with Sara or the one with Omar?") == "" && Names("Maiz or Khaled?") == "", "a question that is not about styles");
            Expect(Easel.Style.Of("a cat like an old oil painting, no photo")?.Name == "Oil painting" && Easel.Style.Of("a cat on a boiler") is null, "the style of a wish");
            var app = typeof(Easel).Assembly; using var page = new System.IO.StreamReader(app.GetManifestResourceStream("easel.html")!);
            var html = page.ReadToEnd(); long all = 0;
            foreach (var s in Easel.Style.All)
            {
                using var sample = app.GetManifestResourceStream(s.File);
                Expect(sample is not null && html.Contains($"\n  {s.Manner}:{{paper:"), $"{s.Name}: {s.File}, {s.Manner}");
                all += sample!.Length;
            }
            Expect(all < 600_000, $"the samples take {all} bytes");
            Expect(html.Contains("content=\"default-src 'none'; img-src data: file:; script-src 'unsafe-inline' file:; style-src 'unsafe-inline'\"") && !html.Contains("http://") && !html.Contains("https://"), "the page can reach the network");
            return Task.CompletedTask;
        });

        await on.Story("a click comes in the title of the window, with this question's key and with what Edge writes behind it", () =>
        {
            Expect(Easel.Clicked("Onyx: 0a1b2c3d 2 - [Guest]", "0a1b2c3d") == 2 && Easel.Clicked("Onyx: 0a1b2c3d 10", "0a1b2c3d") == 10
                && Easel.Clicked("Onyx" + new string('\u2800', 450) + "0a1b2c3d 3 - [Guest]", "0a1b2c3d") == 3, "a click is not heard");
            Expect(Easel.Clicked("Onyx: 11111111 2", "0a1b2c3d") == 0 && Easel.Clicked("Onyx: Saved in Pictures, Onyx - [Guest]", "0a1b2c3d") == 0, "another title counts as a click");
            return Task.CompletedTask;
        });

        // The page keeps every picture by its number and every painting by its job, and it stays open when Onyx ends.
        await on.Story("a window left open by the Onyx before this one: no number of a picture or a painting comes again", () =>
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(Settings.LocalFolder, "easel"));
            (int Art, int Job) Start()
            {
                using var easel = new Easel(new Settings());
                object? Of(string name) => typeof(Easel).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(easel);
                typeof(Easel).GetMethod("Art", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(easel, new object[] { new byte[] { 1 } });
                return ((int)Of("arts")!, (int)Of("job")!);
            }
            var before = Start();
            System.Threading.Thread.Sleep(1100);
            var now = Start();
            Expect(before.Art != now.Art && before.Job != now.Job, $"before: {before}, now: {now}");
            return Task.CompletedTask;
        });

        await on.Story("the picture to change was deleted: the AI hears that there is none, and nothing breaks", async () =>
        {
            using var easel = new Easel(new Settings());
            (string, string?, Easel.Style?)? gone = (System.IO.Path.Combine(folder, "gone.png"), null, null);
            typeof(Easel).GetField("last", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(easel, gone);
            var heard = "";
            try { await easel.Make(new Step.Picture("change", "wide", "make the sky darker"), _ => { }, default); }
            catch (Exception e) { heard = $"{e.GetType().Name}: {e.Message}"; }
            Expect(heard.StartsWith("Miss: ", StringComparison.Ordinal), heard);
        });

        // ---- the chain itself, with a painter and a director that are not there -------------------------------------
        var state = System.IO.Path.Combine(Settings.LocalFolder, "easel", "state.js");
        string Shown() { for (int i = 0; ; i++) try { return System.IO.File.Exists(state) ? System.IO.File.ReadAllText(state) : ""; } catch (System.IO.IOException) when (i < 20) { System.Threading.Thread.Sleep(10); } }
        async Task Until(Func<bool> so, string what) { for (int i = 0; i < 150 && !so(); i++) await Task.Delay(20); Expect(so(), $"{what}; the window has {Shown()}"); }
        Easel.Pictures = System.IO.Path.Combine(folder, "pictures");
        Easel Alone(Painter painter, Settings? settings = null) => new(settings ?? new Settings())
        {
            painter = painter, Show = () => { }, Copy = _ => { },
            Claude = (_, _) => new ScriptedBrain(t => t.Has("The wish:") ? "style: oil painting\nOil, a marzipan cat\nOil, another marzipan cat" : "2\nRemove the moustache of the cat."),
        };
        Step.Picture Wish(string kind, string text) => new(kind, "wide", text);
        async Task<string> Heard(Task<string> made) { try { return await made; } catch (Exception e) { return $"{e.GetType().Name}: {e.Message}"; } }

        await on.Story("the style is answered by voice: the window waits for the picture and does not say that it was stopped", async () =>
        {
            using var painter = new FakePainter(); using var easel = Alone(painter.Client()); using var answered = new CancellationTokenSource();
            var asked = easel.Make(Wish("styles", Which), _ => { }, answered.Token);
            await Until(() => Shown().Contains("style-anime.jpg"), "no cards");
            answered.Cancel(); await Heard(asked);
            Expect(!Shown().Contains("Stopped") && !Shown().Contains("style-anime.jpg"), Shown());
        });

        await on.Story("the log holds nothing that was said, written or ordered, neither of a picture that is made nor of one that fails", async () =>
        {
            using var painter = new FakePainter(); using var easel = Alone(painter.Client());
            var made = await Heard(easel.Make(Wish("photo", "a cat named Marzipan"), _ => { }, default));
            Expect(made.StartsWith("made the picture") && System.IO.Directory.GetFiles(Easel.Pictures, "*Marzipan.png").Length == 1, made);
            Expect(painter.Asked[^1].Contains("Remove the moustache"), "the order of the director did not reach the painter: " + painter.Asked[^1][..200]);
            // The folder goes while it paints, so Windows names the whole path in its answer.
            painter.Before = () => System.IO.Directory.Delete(Easel.Pictures, true);
            Expect((await Heard(easel.Make(Wish("change", "Marzipan with a moustache"), _ => { }, default))).StartsWith("Miss: "), "a picture without a folder");
            var log = System.IO.File.ReadAllText(AppLog.FilePath);
            Expect(log.Contains("try 2 after") && log.Contains("DirectoryNotFoundException"), "the log says too little: " + log);
            foreach (var word in new[] { "marzipan", "moustache" }) Expect(!log.Contains(word, StringComparison.OrdinalIgnoreCase), string.Join("\n", log.Split('\n').Where(l => l.Contains(word, StringComparison.OrdinalIgnoreCase))));
        });

        await on.Story("a question about the style is open: a picture for another request is made, keeps the window, and the next question waits for the first", async () =>
        {
            using var painter = new FakePainter(); using var easel = Alone(painter.Client()); using var first = new CancellationTokenSource(); using var second = new CancellationTokenSource();
            var one = easel.Make(Wish("styles", Which), _ => { }, first.Token);
            await Until(() => Shown().Contains("style-anime.jpg"), "no cards");
            var two = easel.Make(Wish("styles", "Which style: ink, pencil or pastel?"), _ => { }, second.Token);
            var picture = easel.Make(Wish("photo", "a fox"), _ => { }, default);
            Expect(await Task.WhenAny(picture, Task.Delay(5000)) == picture && (await Heard(picture)).StartsWith("made the picture"), "the picture waits");
            await Task.Delay(300);
            Expect(Shown().Contains("\"done\":true") && !Shown().Contains("style-"), "the finished picture lost the window: " + Shown());
            first.Cancel(); await Heard(one);
            await Until(() => Shown().Contains("style-ink.jpg"), "the second question has no cards");
            await Heard(easel.Make(Wish("photo", "an owl"), _ => { }, default));
            second.Cancel(); await Heard(two);
            Expect(Shown().Contains("\"done\":true"), "the answer took the finished picture away: " + Shown());
        });

        await on.Story("a painter that does not answer took too long: nobody stopped it", async () =>
        {
            using var painter = new FakePainter { Hangs = true }; using var easel = Alone(painter.Client(1));
            var heard = await Heard(easel.Make(Wish("photo", "a fox"), _ => { }, default));
            Expect(heard.StartsWith("Miss: ") && heard.Contains("too long") && Shown().Contains("too long"), $"{heard}; the window has {Shown()}");
            // The owner's own stop stays one.
            using var stop = new CancellationTokenSource(300);
            using var other = Alone(painter.Client(30));
            heard = await Heard(other.Make(Wish("photo", "a fox"), _ => { }, stop.Token));
            Expect(heard.StartsWith("TaskCanceledException") || heard.StartsWith("OperationCanceledException"), heard); Expect(Shown().Contains("Stopped"), Shown());
        });

        await on.Story("a PC without the painter: the AI hears it, and the window does not go on as if it painted", async () =>
        {
            using var easel = Alone(new Painter($"http://127.0.0.1:{FakePainter.Free()}", System.IO.Path.Combine(folder, "nothing")));
            var heard = await Heard(easel.Make(Wish("photo", "a fox"), _ => { }, default));
            Expect(heard.StartsWith("Miss: The program for realistic pictures is not on this PC") && Shown().Contains("did not work"), $"{heard}; the window has {Shown()}");
            // "Use picture drawing" must then lead to a drawing, whatever style it names.
            heard = await Heard(easel.Make(Wish("drawing", "an anime fox"), _ => { }, default));
            Expect(heard.Contains("Claude did not write a picture"), "the artist was not asked: " + heard);
        });

        await on.Story("the page reads its state at the moment when the cards come: they still come", async () =>
        {
            using var painter = new FakePainter(); using var easel = Alone(painter.Client()); using var answered = new CancellationTokenSource();
            System.IO.File.WriteAllText(state, "");
            Task<string> asked;
            using (System.IO.File.Open(state, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.Read))
            {
                asked = Task.Run(() => easel.Make(Wish("styles", Which), _ => { }, answered.Token));
                await Task.Delay(250);
            }
            try { await Until(() => Shown().Contains("style-anime.jpg"), "no cards"); } finally { answered.Cancel(); await Heard(asked); }
        });

        await on.Story("Claude is paid with an API key: director and artist get it from the next picture on, and without the key there is no picture on the plan", async () =>
        {
            const string server = "api.anthropic.com";
            var settings = new Settings(); var paid = new ModelChoice(ModelKind.Claude, ModelChoice.ClaudeApi);
            using var painter = new FakePainter(); using var easel = Alone(painter.Client(), settings); using var answered = new CancellationTokenSource();
            var keys = new List<string>(); var make = easel.Claude;
            easel.Claude = (instructions, key) => { keys.Add($"{(instructions.StartsWith("You are the art director") ? "director" : "artist")} {key ?? "plan"}"); return make(instructions, key); };
            try
            {
                // The question warms a director on the plan. Then the owner chooses the key.
                var asked = easel.Make(Wish("styles", Which), _ => { }, answered.Token);
                await Until(() => Shown().Contains("style-anime.jpg"), "no cards");
                answered.Cancel(); await Heard(asked);
                settings.Model = paid; Secrets.Store.Set(server, "made-up");
                Expect((await Heard(easel.Make(Wish("photo", "a fox"), _ => { }, default))).StartsWith("made the picture"), "no picture");
                // This artist writes no picture, so no browser prints one.
                await Heard(easel.Make(Wish("drawing", "a logo"), _ => { }, default));
                Same(new[] { "director plan", "director made-up", "artist made-up" }, keys, "sessions");
                Secrets.Store.Delete(server);
                foreach (var kind in new[] { "photo", "drawing", "styles" }) Expect(await Heard(easel.Make(Wish(kind, Which), _ => { }, default))== "Miss: Type the API key first.", $"{kind} without a key");
                Expect(keys.Count == 3, "without a key: " + keys[^1]);
                settings.Model = new ModelChoice(ModelKind.Claude);
                await Heard(easel.Make(Wish("photo", "a fox"), _ => { }, default));
                Expect(keys[^1] == "director plan", "back on the plan: " + keys[^1]);
            }
            finally { Secrets.Store.Delete(server); }
        });

        await on.Story("the AI calls an anime cat a drawing: it is painted all the same, and a card in a painted style stays one with letters", async () =>
        {
            foreach (var (wish, painted) in new[] { ("an anime cat", true), ("a horse, oil painting", true), ("a red heart", false), ("a watercolour birthday card for Sara", false), ("an anime cat that says \"Hello\"", false), ("an ink logo for Bean There", false) })
            {
                using var painter = new FakePainter(); using var easel = Alone(painter.Client());
                // This artist writes no picture, so no browser prints one.
                await Heard(easel.Make(Wish("drawing", wish), _ => { }, default));
                Expect(painter.Asked.Any(a => a.Contains("marzipan")) == painted, $"{wish}: painted {!painted}");
            }
        });

        await on.Story("words that ask for a picture get painter and director ready, before the AI has read them; other words do not", async () =>
        {
            foreach (var (words, soon) in new[] { ("draw me a cat", true), ("paint a fox in the snow", true), ("ارسم لي قطة", true), ("open Paint and draw a cat", false), ("open Paint", false), ("send her the picture", false) })
            {
                var asked = 0;
                using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "say \"Yes.\"\ndone"));
                await rig.Do(e => e.PaintSoon = () => asked++);
                await rig.Say(words);
                Expect(asked == (soon ? 1 : 0), $"{words}: {asked}");
            }
            using var painter = new FakePainter(); using var easel = Alone(painter.Client());
            var (made, directors) = (easel.Claude, 0);
            easel.Claude = (instructions, key) => { directors++; return made(instructions, key); };
            easel.Ready();
            await Until(() => painter.Asked.Count == 1, "the painter is not warm");
            Expect(directors == 1, $"{directors} directors before the picture");
            Expect((await Heard(easel.Make(Wish("photo", "a fox"), _ => { }, default))).StartsWith("made the picture") && directors == 1, $"{directors} directors");
        });

        await on.Story("the brush begins with the chosen try and does not wait for the large picture, which shows a moment after it is there", async () =>
        {
            // The clock of the page is turned by hand: the choice, eight seconds, the large picture.
            const string Turned = """
                if(!window.begun){window.begun=1;(async()=>{
                const c=document.createElement('canvas');c.width=608;c.height=416;const x=c.getContext('2d');x.fillStyle='#246';x.fillRect(0,0,608,416);x.fillStyle='#fa6';x.arc(300,200,120,0,7);x.fill();
                const i=new Image;i.src=c.toDataURL();await i.decode();for(const n of[1,2,3])arts.set(n,Promise.resolve(i));
                window.requestAnimationFrame=()=>0;let t=performance.now();const wait=()=>new Promise(r=>setTimeout(r,50)),go=ms=>{for(;ms>0;ms-=50)frame(t+=50)};
                const s={rev:1,job:9,say:'Painting',manner:'oil',style:'',size:[608,416],tries:[1,2],pick:2,final:0};onyx(s);await wait();go(8000);
                x.drawImage(canvas,0,0,608,416);const p=x.getImageData(30,30,1,1).data;onyx({...s,rev:2,final:3,done:true,say:'Saved'});await wait();
                let took=0;for(;took<20000&&!(whole&&stage.contains(whole));took+=50)go(50);document.body.dataset.took=`${took} ${p[2]>p[0]}`})()}
                """;
            var place = System.IO.Path.Combine(folder, "page"); System.IO.Directory.CreateDirectory(place);
            using (var from = typeof(Easel).Assembly.GetManifestResourceStream("easel.html")!) using (var to = System.IO.File.Create(System.IO.Path.Combine(place, "easel.html"))) from.CopyTo(to);
            System.IO.File.WriteAllText(System.IO.Path.Combine(place, "state.js"), Turned);
            var edge = (string)typeof(Easel).GetField("Edge", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            using var seen = Process.Start(new ProcessStartInfo(edge)
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
                ArgumentList = { "--headless=new", "--disable-extensions", "--disable-sync", "--no-first-run", "--user-data-dir=" + System.IO.Path.Combine(place, "edge"), "--virtual-time-budget=25000", "--dump-dom", new Uri(System.IO.Path.Combine(place, "easel.html")).AbsoluteUri },
            })!;
            _ = seen.StandardError.ReadToEndAsync();
            var page = await seen.StandardOutput.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(30));
            var m = System.Text.RegularExpressions.Regex.Match(page, "data-took=\"(\\d+) (true|false)\"");
            Expect(m.Success && m.Groups[2].Value == "true" && int.Parse(m.Groups[1].Value) <= 4000, m.Success ? $"painted before the large one came: {m.Groups[2]}; whole {m.Groups[1]} ms after it" : "the page did not get to its end");
        });

        await on.Story("the program crashes: its painter ends with it", async () =>
        {
            // The command line of Windows stands in for the painter: with these arguments it waits for input for ever.
            var tools = System.IO.Path.Combine(folder, "tools"); System.IO.Directory.CreateDirectory(System.IO.Path.Combine(tools, "painter"));
            System.IO.File.Copy(System.IO.Path.Combine(Environment.SystemDirectory, "cmd.exe"), System.IO.Path.Combine(tools, "painter", "sd-server.exe"));
            using var crash = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardOutput = true, UseShellExecute = false, ArgumentList = { "--crash", tools } })!;
            var pid = int.Parse((await crash.StandardOutput.ReadLineAsync())!);
            await crash.WaitForExitAsync();
            Process? left = null;
            try { for (int i = 0; i < 20; i++) { left = Process.GetProcesses().FirstOrDefault(p => p.Id == pid && p.ProcessName == "sd-server"); if (left is null) return; await Task.Delay(100); } }
            finally { left?.Kill(); }
            Expect(false, "the painter goes on alone");
        });

        await on.Story("the painter's program ends a while after the last use, and comes back", async () =>
        {
            var tools = System.IO.Path.Combine(folder, "resting"); System.IO.Directory.CreateDirectory(System.IO.Path.Combine(tools, "painter"));
            var exe = System.IO.Path.Combine(tools, "painter", "sd-server.exe");
            System.IO.File.Copy(System.IO.Path.Combine(Environment.SystemDirectory, "cmd.exe"), exe);
            int Runs() => Process.GetProcessesByName("sd-server").Count(p => { try { return p.MainModule?.FileName.Equals(exe, StringComparison.OrdinalIgnoreCase) == true; } catch (Exception) { return false; } });
            async Task Until(int runs, string when) { for (int i = 0; i < 60 && Runs() != runs; i++) await Task.Delay(100); Expect(Runs() == runs, $"{when}: {Runs()} run"); }
            var port = FakePainter.Free();
            using var painter = new Painter($"http://127.0.0.1:{port}", tools, restMs: 1500);
            var ready = painter.Warm();
            await Until(1, "a picture is wanted");
            using (new FakePainter(port))
            {
                await ready;
                await Task.Delay(1000);
                await painter.Paint("a fox", 64, 48, null, default);
                await Task.Delay(1000);
                Expect(Runs() == 1, "it ended though it was used a second ago");
                await Until(0, "nobody asks any more");
            }
            ready = painter.Warm();
            await Until(1, "the next picture");
            using (new FakePainter(port)) await ready;

            foreach (var words in new[] { "How about you draw me a retro dog?", "Okay, make a chaotic picture and then install it", "ارسم لي قطة" }) Expect(Easel.Wanted.IsMatch(words), words);
            foreach (var words in new[] { "open Discord and tell Maiz I'm late", "send the picture to Sara", "افتح الموقع الرسمي" }) Expect(!Easel.Wanted.IsMatch(words), words);
        });

        await on.Story("the director's verdict: the best try and what to repair, whatever way it is written", () =>
        {
            void Is(string said, int pick, string repair) { var v = Easel.Verdict(said, 4); Expect(v == (pick, repair), $"{said}: {v}"); }
            Is("3\nRemove the signature in the lower right corner. Give the cat one tail.", 3, "Remove the signature in the lower right corner. Give the cat one tail.");
            Is("2\nnone", 2, ""); Is("**2**\nNone.", 2, ""); Is("Try 4: Close the left eye", 4, "Close the left eye."); Is("", 1, ""); Is("7\nnone", 1, "");
            return Task.CompletedTask;
        });

        await on.Story("the last pass takes invented signatures out, whatever the judge saw, and leaves words that were asked for", () =>
        {
            var oil = Easel.Style.Of("oil");
            Expect(Easel.Order("", false, oil).StartsWith("Remove every signature, seal,") && Easel.Order("Give the cat one tail.", false, oil).StartsWith("Give the cat one tail. Remove every signature, seal,"), "a signature may stay");
            Expect(Easel.Order("", true, null) is var words && words.StartsWith("Keep everything else") && !words.Contains("Remove"), "it removes the words that were asked for");
            return Task.CompletedTask;
        });

        await on.Story("the SVG: a half written one is closed, and nothing in it can run or load", () =>
        {
            const string Head = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 1200 900\">";
            Expect(Easel.Clean("Here it is:\n" + Head + "\n<g fill=\"red\">\n<circle cx=\"5\" cy=\"5\" r=\"3\"/>\n<path d=\"M0 0L5") == Head + "<g fill=\"red\"><circle cx=\"5\" cy=\"5\" r=\"3\" /></g></svg>", "half: " + Easel.Clean(Head + "\n<g fill=\"red\">\n<circle cx=\"5\" cy=\"5\" r=\"3\"/>\n<path d=\"M0 0L5"));
            var bad = Easel.Clean(Head + "<script>alert(1)</script><style>@import url(http://x.test/a.css)</style><image href=\"http://x.test/a.png\"/><foreignObject><b>x</b></foreignObject><a href=\"http://x.test\"><rect width=\"9\" height=\"9\"/></a>"
                + "<rect width=\"5\" height=\"5\" onclick=\"alert(1)\" fill=\"url(http://x.test/f)\" stroke=\"url(#g)\"/><use href=\"file:///C:/secret.svg#a\"/><animate attributeName=\"x\"/><!-- note --></svg> and more words");
            Expect(bad == Head + "<rect width=\"5\" height=\"5\" stroke=\"url(#g)\" /></svg>", "cleaned: " + bad);
            Expect(Easel.Clean("OK") is null && Easel.Clean("<svg xmlns=\"http://www.w3.org/2000/svg\"><rect/></svg>") is null && Easel.Clean(Head.Replace("1200 900", "99999 900") + "</svg>") is null, "no picture, no size, a huge size");
            Expect(Easel.Named("A ginger cat: waving, in SPACE / with \"stars\" and more words", new DateTime(2026, 12, 24, 3, 5, 9)) == "2026-12-24 03.05.09 A ginger cat waving in SPACE.png", Easel.Named("A ginger cat: waving, in SPACE / with \"stars\" and more words", new DateTime(2026, 12, 24, 3, 5, 9)));
            return Task.CompletedTask;
        });
    }
}

/// <summary>Answers like the painter's server, with one grey picture for every wish.</summary>
internal sealed class FakePainter : IDisposable
{
    private readonly HttpListener http;
    private readonly string at;
    /// <summary>What it was asked to paint.</summary>
    public List<string> Asked { get; } = new();
    /// <summary>It takes a wish and never says anything again.</summary>
    public bool Hangs { get; init; }
    /// <summary>What happens on the PC before a picture is ready.</summary>
    public Action Before { get; set; } = () => { };

    public FakePainter(int? port = null) { http = Listen(ref port); at = $"http://127.0.0.1:{port}"; _ = Serve(); }
    public Painter Client(int seconds = 30)
    {
        // The server runs, so its program is on the PC.
        var tools = System.IO.Path.Combine(Settings.LocalFolder, "tools"); System.IO.Directory.CreateDirectory(System.IO.Path.Combine(tools, "painter"));
        System.IO.File.WriteAllText(System.IO.Path.Combine(tools, "painter", "sd-server.exe"), "");
        return new(at, tools, seconds);
    }
    public static int Free() { using var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); l.Start(); return ((IPEndPoint)l.LocalEndpoint).Port; }

    /// <summary>A server on this port, or on a free one. A check that runs beside this one can take that between the look and the start, and then it is the next one.</summary>
    public static HttpListener Listen(ref int? port)
    {
        for (int n = 0; ; n++)
        {
            var (web, at) = (new HttpListener(), port ?? Free());
            web.Prefixes.Add($"http://127.0.0.1:{at}/");
            try { web.Start(); port = at; return web; }
            catch (HttpListenerException) when (port is null && n < 5) { web.Close(); }
        }
    }

    private async Task Serve()
    {
        using var grey = new System.Drawing.Bitmap(64, 48); using var png = new System.IO.MemoryStream(); grey.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        var done = $"{{\"status\":\"completed\",\"result\":{{\"images\":[{{\"b64_json\":\"{Convert.ToBase64String(png.ToArray())}\"}}]}}}}";
        try
        {
            while (true)
            {
                var c = await http.GetContextAsync();
                var path = c.Request.Url!.AbsolutePath;
                if (path.EndsWith("img_gen")) { using var r = new System.IO.StreamReader(c.Request.InputStream); Asked.Add(await r.ReadToEndAsync()); }
                if (Hangs && !path.EndsWith("capabilities")) continue;
                if (path.Contains("/jobs/")) Before();
                var body = Encoding.UTF8.GetBytes(path.EndsWith("img_gen") ? "{\"id\":\"1\"}" : done);
                c.Response.ContentType = "application/json"; await c.Response.OutputStream.WriteAsync(body); c.Response.Close();
            }
        }
        catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { }
    }

    public void Dispose() => http.Close();
}
