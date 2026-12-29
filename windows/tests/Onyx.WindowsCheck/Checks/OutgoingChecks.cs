using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>What really leaves this PC, byte by byte, with made-up secrets: a server here and a program in Claude's place keep all that they are sent.</summary>
internal sealed class OutgoingChecks : ICheck
{
    public string Name => "outgoing";
    public const string Caught = "ONYX_CHECK_CAUGHT";
    private const string Secret = "90817263", Key = "sk-test-0123456789abcdefghij", Rule = "Remember that my password on Example Center is " + Secret;

    /// <summary>Claude's place: keeps its instructions and every line, and answers each turn.</summary>
    public static int StandIn(string[] args, string caught)
    {
        using var to = new StreamWriter(new FileStream(caught, FileMode.Append, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false)) { AutoFlush = true };
        to.WriteLine("ARGS " + string.Join(' ', args));
        to.WriteLine("SYSTEM " + File.ReadAllText(args[Array.IndexOf(args, "--system-prompt-file") + 1]).ReplaceLineEndings("\\n"));
        using var from = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        while (from.ReadLine() is { } line)
        {
            to.WriteLine("LINE " + line);
            if (line.Contains("(dies)", StringComparison.Ordinal)) return 1;
            // Mega's first task waits for the words that are added to it.
            if (!line.Contains("(waits)", StringComparison.Ordinal)) Console.WriteLine("""{"type":"stream_event","event":{"type":"message_start"}}""" + "\n" + """{"type":"result","is_error":false,"result":"done"}""");
        }
        return 0;
    }

    private static async Task<string> Read(string file)
    {
        for (var i = 0; ; i++)
            try { using var s = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)); return s.ReadToEnd(); }
            catch (IOException) when (i < 100) { await Task.Delay(50); }
    }

    private static void Clean(string sent, string what)
    {
        Expect(!sent.Contains(Secret, StringComparison.Ordinal) && !sent.Contains("hunter2x", StringComparison.Ordinal), what + ": the secret was sent");
        Expect(!sent.Contains(Key, StringComparison.Ordinal), what + ": the key was sent in the text");
    }

    /// <summary>An AI server on this PC that keeps each body, and refuses the first so many.</summary>
    private sealed class Server : IDisposable
    {
        private readonly HttpListener web = new();
        public readonly List<string> Bodies = new();
        public string Address { get; }
        public Server(string answer)
        {
            using (var free = new TcpListener(IPAddress.Loopback, 0)) { free.Start(); Address = $"http://{free.LocalEndpoint}/"; }
            web.Prefixes.Add(Address); web.Start();
            _ = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        var c = await web.GetContextAsync();
                        if (c.Request.HttpMethod == "POST") { using var r = new StreamReader(c.Request.InputStream, Encoding.UTF8); var body = await r.ReadToEndAsync(); lock (Bodies) Bodies.Add(body); }
                        c.Response.ContentType = "text/event-stream";
                        var bytes = Encoding.UTF8.GetBytes("data: " + new System.Text.Json.Nodes.JsonObject { ["choices"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["delta"] = new System.Text.Json.Nodes.JsonObject { ["content"] = answer } }) }.ToJsonString() + "\n\ndata: [DONE]\n\n");
                        await c.Response.OutputStream.WriteAsync(bytes);
                        c.Response.Close();
                    }
                }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { }
            });
        }
        public string All { get { lock (Bodies) return string.Join("\n", Bodies); } }
        public void Dispose() => web.Close();
    }

    public async Task Run(Headless on, string folder)
    {
        await on.Story("a password in a rule of restored settings is in no request, and the rule itself still is", async () =>
        {
            // Settings from before, as an older version or a backup leaves them.
            new Settings { Rules = [Rule, "Always answer in English"], Facts = ["my wifi password is hunter2x"], Model = new ModelChoice(ModelKind.Local) }.Save();
            var settings = Settings.Load();
            Expect(settings.Rules.Contains(Rule), "the owner's rule was changed without them");
            using var server = new Server("say \"It is 18 degrees.\"\ndone");
            using var ai = new ServerSession(new Uri(server.Address + "v1"), "m", Key, true);
            using var rig = await Rig.Start(new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"))), new ScriptedBrain(_ => "done"), settings, real: () => new Brains(() => ai, () => ai));
            await rig.Say("what is the weather today");
            await rig.Say("and what is it tomorrow");
            Expect(server.Bodies.Count >= 2, $"only {server.Bodies.Count} requests came");
            Clean(server.All, "the requests");
            Expect(server.All.Contains("my password on Example Center is " + Core.Outgoing.Mask) && server.All.Contains("Always answer in English") && server.All.Contains("what is the weather today"), "the rest of it is missing: " + server.All[..Math.Min(400, server.All.Length)]);
        });

        await on.Story("the owner's own words with a password go nowhere, and they hear why", async () =>
        {
            using var server = new Server("say \"OK.\"\ndone");
            using var ai = new ServerSession(new Uri(server.Address + "v1"), "m", null, true);
            using var rig = await Rig.Start(new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"))), new ScriptedBrain(_ => "done"), new Settings(), real: () => new Brains(() => ai, () => ai));
            await rig.Say("log in to the site, my password is hunter2x");
            Expect(server.Bodies.Count == 0 || !server.All.Contains("log in to the site"), "it was sent");
            Clean(server.All, "the request");
            Expect(rig.Shown.Concat(rig.Told.Select(t => t.Text)).Any(s => s.Contains("stays on this PC", StringComparison.Ordinal)), "the owner was not told: " + string.Join(" | ", rig.Shown));
            // The next one is served as always.
            await rig.Say("what is the weather today");
            Expect(server.All.Contains("what is the weather today"), "the next request was not sent");
        });

        await on.Story("a step that would type the mark in place of a password is not done", async () =>
        {
            var asked = 0;
            var brain = new ScriptedBrain(_ => ++asked == 1 ? $"type 1 \"{Core.Outgoing.Mask}\"\ndone" : "say \"Type it yourself.\"\ndone");
            using var rig = await Rig.Start(new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"))), brain);
            await rig.Say("put the thing from my rule into the box");
            Expect(!rig.Desk.Did.Any(d => d.Contains("secret-hidden", StringComparison.Ordinal)), "it was typed: " + string.Join(", ", rig.Desk.Did));
        });

        await on.Story("claude.exe gets no secret: not in its instructions, not in a turn, and not when the turn is sent again after a crash", async () =>
        {
            var caught = Path.Combine(folder, "claude.txt");
            Environment.SetEnvironmentVariable(Caught, caught);
            try
            {
                using var s = new ClaudeSession("m", true, Path.Combine(folder, "brain"), null, Environment.ProcessPath, "Rules: " + Rule, Key);
                async Task Turn(string words) { await foreach (var _ in s.Lines(words)) { } }
                await Turn($"tool result: {{\"password\":\"hunter2x\"}} and the key {Key}");
                try { await Turn("(dies) my password is hunter2x"); } catch (BrainError) { }
                await Turn("again: my password is hunter2x, open the site");
                var sent = await Read(caught);
                Clean(sent, "claude.exe");
                Expect(sent.Split('\n').Count(l => l.StartsWith("SYSTEM ", StringComparison.Ordinal)) == 2 && sent.Split('\n').Count(l => l.StartsWith("LINE ", StringComparison.Ordinal)) >= 3 && sent.Contains("open the site"), "not all of it came:\n" + sent);
                foreach (var file in Directory.EnumerateFiles(Path.Combine(folder, "brain"), "*", SearchOption.AllDirectories)) Clean(File.ReadAllText(file), "the file " + Path.GetFileName(file));
            }
            finally { Environment.SetEnvironmentVariable(Caught, null); }
        });

        await on.Story("Mega gets no secret: not in its instructions, its task, what went before, or words that are added", async () =>
        {
            var caught = Path.Combine(folder, "mega.txt");
            Environment.SetEnvironmentVariable(Caught, caught);
            try
            {
                var mega = Engine.RealMega(Path.Combine(folder, "mega-brain"), Core.Mega.Instructions([], [Rule], Humour.Calm), Key, Environment.ProcessPath);
                var work = Task.Run(async () => { await foreach (var _ in mega.Work("Before: my wifi password is hunter2x\n", $"(waits) find a hotel, my password is {Secret}", CancellationToken.None)) { } });
                for (var i = 0; i < 200 && !(File.Exists(caught) && (await Read(caught)).Contains("(waits)")); i++) await Task.Delay(50);
                mega.Add("the pin is 4821 and it has to have a pool, password hunter2x");
                await work.WaitAsync(TimeSpan.FromSeconds(20));
                var sent = await Read(caught);
                Clean(sent, "Mega");
                Expect(!sent.Contains("4821") && sent.Contains("find a hotel") && sent.Contains("have a pool"), "not as it should be:\n" + sent);
            }
            finally { Environment.SetEnvironmentVariable(Caught, null); }
        });

        await on.Story("no secret gets into the log, also when the line is cut off in the middle of it", () =>
        {
            AppLog.Info("check", new string('x', 590) + " password: hunter2x");
            AppLog.Error("check", new InvalidOperationException("HTTP 401 for https://bob:hunter2x@example.com", new IOException($"Authorization: Bearer {Key}")));
            var log = File.ReadAllText(AppLog.FilePath);
            Clean(log, "the log");
            Expect(!log.Contains("hunt") && log.Contains("HTTP 401"), log);
            return Task.CompletedTask;
        });

        await on.Story("copies of the settings that hold a password are found, whether whole or damaged, and others are not", () =>
        {
            Directory.CreateDirectory(Settings.Folder);
            void Put(string name, string text) => File.WriteAllText(Path.Combine(Settings.Folder, name), text);
            Put("settings.json.before-a", $$"""{"rules":["{{Rule}}"]}"""); Put("settings.json.before-b", """{"rules":["Always answer in English"],"passwordNote":true}"""); Put("settings.json.damaged", $$"""{"rules":["{{Rule}}",""");
            Same(["settings.json.before-a", "settings.json.damaged"], Settings.CopiesWithSecrets().Select(f => Path.GetFileName(f)!).Order(), "copies");
            Expect(new Settings().AddRule(Rule) == false, "a new rule with a password was kept");
            return Task.CompletedTask;
        });
    }
}
