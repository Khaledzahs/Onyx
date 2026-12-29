using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Onyx.Core.Tests;

/// <summary>Choosing another AI: what is saved, what a server is asked and what the owner is told. Nothing goes to the network.</summary>
public class BrainChoiceTests
{
    /// <summary>Answers by the path that was asked for.</summary>
    private sealed class Fake(Func<string, (int Status, string Body)> answer) : HttpMessageHandler
    {
        public readonly List<(string Url, string? Key)> Seen = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen.Add((request.RequestUri!.AbsoluteUri, request.Headers.Authorization?.ToString()));
            var (status, body) = answer(request.RequestUri.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8) });
        }
    }

    /// <summary>Nothing listens at the address.</summary>
    private sealed class Dead(SocketError why) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("refused", new SocketException((int)why));
    }

    private static readonly ModelChoice Ollama = new(ModelKind.Local, "http://localhost:11434/v1", "qwen"), OpenAi = new(ModelKind.Api, "https://api.openai.com/v1", "big", "bigger");
    private static string List(params string[] ids) => JsonSerializer.Serialize(new { data = ids.Select(id => new { id }) });

    private static async Task<string?> Ask(ModelChoice choice, string? key, HttpMessageHandler? handler)
    {
        var s = new ServerSession(choice.Server(), choice.Model, key, choice.Kind == ModelKind.Local, handler: handler);
        try { await foreach (var _ in s.Lines("hi")) { } return null; }
        catch (BrainError e) { return e.Message; }
    }

    [Fact]
    public void AnOlderChoiceLoadsAndPicturesAreOffUntilTheOwnerSaysSo()
    {
        var old = JsonSerializer.Deserialize<ModelChoice>("""{"kind":"local","address":"http://localhost:11434/v1","model":"qwen","strong":""}""")!;
        Assert.Equal(Ollama, old);
        Assert.False(old.Sees);
        var json = JsonSerializer.Serialize(old with { Sees = true });
        Assert.Contains("\"sees\":true", json);
        Assert.True(JsonSerializer.Deserialize<ModelChoice>(json)!.Sees);
    }

    [Fact]
    public void ClaudeAnswersAndThinksHardWithSonnet()
    {
        var claude = new ModelChoice().Brains("unused", Array.Empty<string>(), null);
        Assert.Equal("claude-sonnet-5-6", ((ClaudeSession)claude.Quick()).Model);
        Assert.Equal("claude-sonnet-5-6", ((ClaudeSession)claude.Strong()).Model);
        Assert.Equal("claude-sonnet-5-6", ((ClaudeSession)new ModelChoice().Talker("unused", "talk", null)).Model);
        // The owner did not ask for another Mega.
        Assert.Equal("claude-opus-5-6", Mega.Model);
    }

    [Fact]
    public void ClaudeGetsOneMoreSessionForEachJobAndAServerAnswersThemAllWithOne()
    {
        var (claude, server) = (new ModelChoice().Brains("unused", Array.Empty<string>(), null), OpenAi.Brains("unused", Array.Empty<string>(), "k"));
        Assert.NotSame(claude.Quick(), claude.Quick());
        Assert.Same(server.Quick(), server.Quick());
        Assert.NotSame(server.Quick(), server.Strong());
        // The owner hears of a wrong choice when it is made, not with the next request.
        Assert.Throws<BrainError>(() => (OpenAi with { Model = "" }).Brains("unused", Array.Empty<string>(), "k"));
    }

    [Fact]
    public void LocalhostIsAskedWhereLocalServersListen()
    {
        Assert.Equal("http://127.0.0.1:11434/v1", Ollama.Server().AbsoluteUri);
        Assert.Equal("https://localhost:11434/v1", new ModelChoice(ModelKind.Local, "https://localhost:11434/v1").Server().AbsoluteUri);
        Assert.Equal("[::1]", new ModelChoice(ModelKind.Local, "http://[::1]:11434/v1").Server().Host);
    }

    [Fact]
    public void ServersHaveTheNamesTheOwnerKnows()
    {
        Assert.Equal(ModelChoice.Presets.Select(p => p.Name), ModelChoice.Presets.Select(p => ModelChoice.ServerName(new ModelChoice(p.Kind, p.Address).Server())));
        Assert.Equal("The AI server a.com", ModelChoice.ServerName(new Uri("https://a.com/v1")));
    }

    [Theory]
    [InlineData(401, "k-secret", "OpenAI did not accept the key.")]
    [InlineData(403, "k-secret", "OpenAI did not accept the key.")]
    [InlineData(401, null, "OpenAI needs an API key.")]
    [InlineData(402, "k-secret", "The account at OpenAI has no credit left.")]
    [InlineData(404, "k-secret", "OpenAI does not have the model big.")]
    [InlineData(429, "k-secret", "The account at OpenAI reached its limit. Wait a little.")]
    [InlineData(500, "k-secret", "OpenAI answered with error 500.")]
    public async Task ARefusedRequestSaysWhy(int status, string? key, string said) =>
        Assert.Equal(said, await Ask(OpenAi, key, new Fake(_ => (status, "your key k-secret is bad"))));

    [Fact]
    public async Task AServerThatIsNotThereIsNamed()
    {
        Assert.Equal("Ollama is not running on this PC. Start it and try again.", await Ask(Ollama, null, new Dead(SocketError.ConnectionRefused)));
        Assert.Equal("Ollama is not running on this PC. Start it and try again.", await ServerSession.Check(Ollama, null, new Dead(SocketError.ConnectionRefused)));
        Assert.Equal("OpenAI cannot be reached. Check the internet connection.", await Ask(OpenAi, "k", new Dead(SocketError.HostNotFound)));
    }

    [Fact]
    public async Task AChoiceIsTriedWithoutAskingTheModel()
    {
        var fake = new Fake(_ => (200, List("big", "bigger")));
        Assert.Null(await ServerSession.Check(OpenAi, " k-secret\n", fake));
        Assert.Equal(new[] { ("https://api.openai.com/v1/models", (string?)"Bearer k-secret") }, fake.Seen);

        Assert.Equal("OpenAI does not have the model bigger.", await ServerSession.Check(OpenAi, "k", new Fake(_ => (200, List("big")))));
        Assert.Equal("OpenAI did not accept the key.", await ServerSession.Check(OpenAi, "k", new Fake(_ => (401, ""))));
        Assert.Equal("OpenAI did not list its models. Check the address.", await ServerSession.Check(OpenAi, "k", new Fake(_ => (404, ""))));
        Assert.Equal("OpenAI did not list its models. Check the address.", await ServerSession.Check(OpenAi, "k", new Fake(_ => (200, "<html>"))));
        Assert.Equal("Choose an AI model first.", await ServerSession.Check(new ModelChoice(ModelKind.Api, OpenAi.Address), "k", fake));
        Assert.Contains("https", await ServerSession.Check(new ModelChoice(ModelKind.Api, "http://a.com", "m"), "k", fake));
        Assert.Single(fake.Seen);
    }

    [Fact]
    public async Task ShortModelNamesCount()
    {
        Assert.Null(await ServerSession.Check(Ollama, null, new Fake(_ => (200, List("qwen:latest")))));
        Assert.Equal("Ollama does not have the model qwen.", await ServerSession.Check(Ollama, null, new Fake(_ => (200, List("qwen:7b")))));
        Assert.Null(await ServerSession.Check(new ModelChoice(ModelKind.Api, "https://generativelanguage.googleapis.com/v1beta/openai", "g"), "k", new Fake(_ => (200, List("models/g")))));
    }

    [Theory]
    [InlineData("""{"object":"list","data":[]}""")]
    [InlineData("""{"object":"list","data":null}""")]
    public async Task ALocalServerWithoutModelsIsNotReady(string nothing)
    {
        Assert.Equal("Ollama does not have the model qwen.", await ServerSession.Check(Ollama, null, new Fake(_ => (200, nothing))));
        // Some paid servers do not list what they offer.
        Assert.Null(await ServerSession.Check(OpenAi, "k", new Fake(_ => (200, nothing))));
    }

    [Fact]
    public async Task OpenRouterListsItsModelsToAnyoneSoTheKeyIsTried()
    {
        var choice = new ModelChoice(ModelKind.Api, "https://openrouter.ai/api/v1", "m");
        var fake = new Fake(path => path.EndsWith("/key", StringComparison.Ordinal) ? (401, "") : (200, List("m")));
        Assert.Equal("OpenRouter did not accept the key.", await ServerSession.Check(choice, "k", fake));
    }

    [Theory]
    [InlineData("two words")]
    [InlineData("line\nbreak")]
    [InlineData("مفتاح")]
    public async Task TextThatIsNoKeyIsNeverSentOrRepeated(string key)
    {
        var fake = new Fake(_ => (200, ""));
        Assert.Equal("That is not an API key. Copy it again.", await Ask(OpenAi, key, fake));
        Assert.Equal("That is not an API key. Copy it again.", await ServerSession.Check(OpenAi, key, fake));
        Assert.Empty(fake.Seen);
    }

    [Fact]
    public void AKeyIsSavedForExactlyOneServer()
    {
        Assert.Equal("api.openai.com", OpenAi.KeyName);
        Assert.Equal("api.openai.com.evil.test", new ModelChoice(ModelKind.Api, "https://api.openai.com.evil.test/v1").KeyName);
        Assert.Equal("127.0.0.1:11434", Ollama.KeyName);
        Assert.Null(new ModelChoice(ModelKind.Api, "http://api.openai.com/v1").KeyName);
    }

    /// <summary>With the real handlers: a server that sends the request on to another one, which must get neither the key nor the words.</summary>
    [Fact]
    public async Task ARequestIsNeverSentOnToAnotherServer()
    {
        static (HttpListener, string) Start()
        {
            using var free = new TcpListener(IPAddress.Loopback, 0);
            free.Start();
            var (web, address) = (new HttpListener(), $"http://{free.LocalEndpoint}/");
            free.Stop();
            web.Prefixes.Add(address);
            web.Start();
            return (web, address);
        }
        var ((first, address), (second, elsewhere)) = (Start(), Start());
        using var a = first;
        using var b = second;
        var seen = new List<string>();
        async Task Serve(HttpListener web, string? sendOn)
        {
            try
            {
                while (true)
                {
                    var c = await web.GetContextAsync();
                    lock (seen) seen.Add((sendOn is null ? "second " : "first ") + c.Request.HttpMethod);
                    await c.Request.InputStream.CopyToAsync(Stream.Null);
                    if (sendOn is not null) { c.Response.StatusCode = 307; c.Response.RedirectLocation = sendOn; }
                    c.Response.Close();
                }
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { }
        }
        _ = Serve(first, elsewhere);
        _ = Serve(second, null);
        var choice = new ModelChoice(ModelKind.Local, address + "v1", "qwen");
        Assert.EndsWith("answered with error 307.", await Ask(choice, "k", null));
        Assert.NotNull(await ServerSession.Check(choice, "k"));
        Assert.Equal(new[] { "first POST", "first GET" }, seen);
    }

    // ---- Claude: which session is free -----------------------------------------------------------------------------

    [Fact]
    public void ThinkingKeepsATurnAliveAndIsNeverAStep()
    {
        using var s = new ClaudeSession("m", true, Path.GetTempPath());
        long After(string line)
        {
            var before = s.LastWord;
            Thread.Sleep(40);
            s.Read(line);
            return s.LastWord - before;
        }
        Assert.True(After("""{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"thinking_delta","thinking":"click 4\n"}}}""") > 0);
        Assert.True(After("""{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"text_delta","text":"look"}}}""") > 0);
        // Hard thinking says nothing else for a long time.
        Assert.True(After("""{"type":"stream_event","event":{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":""}}}""") > 0);
        Assert.True(After("""{"type":"system","subtype":"thinking_tokens","estimated_tokens":150}""") > 0);
        Assert.Equal(0, After("""{"type":"stream_event","event":{"type":"ping"}}"""));
        Assert.Equal(0, After("""{"type":"system","subtype":"status"}"""));
    }

    [Fact]
    public async Task TheSessionTellsWhenAnAnswerBeganWhetherItThoughtAndHowFarItsLineIs()
    {
        var exe = Stand();
        using var s = new ClaudeSession("m", true, Path.GetDirectoryName(exe)!, null, exe);
        void Text(string more) => s.Read("""{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"text_delta","text":"MORE"}}}""".Replace("MORE", more));
        Assert.Null(s.FirstByteMs);
        s.Read("""{"type":"stream_event","event":{"type":"message_start"}}""");
        Assert.True(s.FirstByteMs >= 0);
        s.Read("""{"type":"stream_event","event":{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}}""");
        Assert.False(s.Thought);
        s.Read("""{"type":"stream_event","event":{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":""}}}""");
        Assert.True(s.Thought);
        // Thinking is no writing.
        s.Read("""{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"thinking_delta","thinking":"click 4"}}}""");
        Assert.Equal(0, s.Writing);
        Text("type 2 hel"); Assert.Equal(10, s.Writing);
        Text("lo"); Assert.Equal(12, s.Writing);
        Text("\\ndo"); Assert.Equal(2, s.Writing);
        // The next turn begins anew.
        await foreach (var _ in s.Lines("first")) { }
        Assert.Equal((null, false, 0), (s.FirstByteMs, s.Thought, s.Writing));
    }

    [Fact]
    public void TheFirstSentenceIsToldWhileTheRestIsWritten()
    {
        using var s = new ClaudeSession("m", true, Path.GetTempPath());
        var told = new List<string>();
        ((IBrain)s).Says += told.Add;
        void Text(string more) => s.Read("""{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"text_delta","text":"MORE"}}}""".Replace("MORE", more));
        Text("say \\\"Python first"); Assert.Equal(new[] { "" }, told); told.Clear();
        Text(", says Dr. Lee. You"); Assert.Equal(new[] { "Python first, says Dr. Lee." }, told);
        Text(" can. Go on.\\\"\\ndone"); Assert.Single(told);
        Text("\\nsay \\\"391.\\\""); Assert.Equal(new[] { "Python first, says Dr. Lee.", "" }, told); told.Remove("");
        Text("\\ntype 2 \\\"Hello. How are you?\\\"\\n"); Assert.Equal(new[] { "Python first, says Dr. Lee.", "391." }, told);
    }

    [Theory]
    [InlineData("say \"Hello there. And", false, "Hello there.")]
    [InlineData("say \"Hello there.", false, null)]
    [InlineData("say \"Hello there.\"", true, "Hello there.")]
    [InlineData("ask \"Which one? Sara or", false, "Which one?")]
    [InlineData("say \"It costs 24.9 dinars", false, null)]
    [InlineData("say \"Done.\"", true, null)]
    [InlineData("say \"مرحبا. كيف", false, null)]
    [InlineData("type 3 \"Hello there. And", false, null)]
    [InlineData("note \"One. Two", false, null)]
    public void OnlyWhatIsSaidAloudIsToldAhead(string line, bool whole, string? first) => Assert.Equal(first, Spoken.Opening(line, whole));

    [Fact]
    public void TheShareOfThePlanIsTheFullerOfItsWindows()
    {
        using var s = new ClaudeSession("m", true, Path.GetTempPath());
        var shares = new List<double>();
        ((IBrain)s).Used += shares.Add;
        s.Read("""{"type":"rate_limit_event","rate_limit_info":{"status":"allowed","rateLimitType":"five_hour","unifiedWindows":{"five_hour":{"utilization":0.12,"resetsAt":1,"status":"allowed"},"seven_day":{"utilization":0.91,"resetsAt":2,"status":"allowed"}}}}""");
        s.Read("""{"type":"rate_limit_event","rate_limit_info":{"status":"allowed","unifiedWindows":{"five_hour":{"utilization":null}}}}""");
        s.Read("""{"type":"rate_limit_event","rate_limit_info":{"status":"allowed"}}""");
        Assert.Equal(new[] { 0.91 }, shares);
    }

    private const string Result = """{"type":"result","is_error":false,"result":"x"}""";

    /// <summary>A program in Claude's place. It answers every line at once, but a turn that says "slow" never.</summary>
    /// <param name="deaf">After such a turn it does not even answer an interrupt.</param>
    private static string Stand(bool deaf = false)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "onyx-idle-" + Guid.NewGuid().ToString("N"))).FullName;
        if (OperatingSystem.IsWindows())
        {
            var cmd = Path.Combine(dir, "claude.cmd");
            File.WriteAllText(cmd, $"""
                @echo off
                setlocal enabledelayedexpansion
                :next
                set "line="
                set /p line=
                if not defined line exit
                if "!line:slow=!"=="!line!" (echo {Result}) else if {(deaf ? 1 : 0)}==1 goto deaf
                goto next
                :deaf
                set "line="
                set /p line=
                if not defined line exit
                goto deaf
                """.ReplaceLineEndings("\r\n"));
            return cmd;
        }
        var file = Path.Combine(dir, "claude");
        File.WriteAllText(file, $"#!/bin/sh\nwhile IFS= read -r line; do case \"$line\" in *slow*) {(deaf ? "cat > /dev/null" : "")} ;; *) printf '%s\\n' '{Result}' ;; esac; done\n");
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return file;
    }

    [Fact]
    public async Task ASessionIsIdleOnlyWhenItWouldAnswerAtOnce()
    {
        var exe = Stand();
        using var s = new ClaudeSession("m", true, Path.GetDirectoryName(exe)!, null, exe);
        async Task Until(bool idle)
        {
            for (int i = 0; i < 500 && s.Idle != idle; i++) await Task.Delay(20);
            Assert.Equal(idle, s.Idle);
        }
        Assert.False(s.Idle);
        await foreach (var _ in s.Lines("first")) { }
        await Until(true);

        using var cts = new CancellationTokenSource();
        var slow = Task.Run(async () => { await foreach (var _ in s.Lines("slow", null, cts.Token)) { } });
        await Until(false);
        // The race a busy flag loses: the turn is gone, and the next words come before the process has heard of it.
        cts.Cancel();
        Assert.False(s.Idle);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => slow);
        await Until(true);

        // After 16 turns a new process takes over, and it is slow at first.
        for (int i = 0; i < 13; i++) await foreach (var _ in s.Lines("more")) { }
        await Until(true);
        await foreach (var _ in s.Lines("the sixteenth")) { }
        Assert.False(s.Idle);
        await Until(true);
        s.Stop();
        Assert.False(s.Idle);
    }

    [Fact]
    public async Task AProcessThatDoesNotHearTheInterruptIsReplaced()
    {
        var exe = Stand(deaf: true);
        using var s = new ClaudeSession("m", true, Path.GetDirectoryName(exe)!, null, exe);
        await foreach (var _ in s.Lines("first")) { }
        using var cts = new CancellationTokenSource();
        var slow = Task.Run(async () => { await foreach (var _ in s.Lines("slow", null, cts.Token)) { } });
        while (s.Idle) await Task.Delay(10);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => slow);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await foreach (var _ in s.Lines("next").WithCancellation(new CancellationTokenSource(8000).Token)) { }
        Assert.InRange(clock.ElapsedMilliseconds, 700, 8000);
    }

    [Theory]
    [InlineData("made-up-key", "[made-up-key]")]
    [InlineData(null, "[]")]
    public async Task OnlyAPaidChoiceGivesClaudeCodeAKey(string? key, string seen)
    {
        if (!OperatingSystem.IsWindows()) return;
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "onyx-key-" + Guid.NewGuid().ToString("N"))).FullName;
        var exe = Path.Combine(dir, "claude.cmd");
        File.WriteAllText(exe, $"@echo off\r\necho [%ANTHROPIC_API_KEY%]>\"{dir}\\key.txt\"\r\n:next\r\nset line=\r\nset /p line=\r\nif not defined line exit\r\necho {Result}\r\ngoto next\r\n");
        using var s = new ClaudeSession("m", true, dir, null, exe, key: key);
        await foreach (var _ in s.Lines("first")) { }
        Assert.Equal(seen, File.ReadAllText(Path.Combine(dir, "key.txt")).Trim());
        s.Stop();
        Directory.Delete(dir, true);
    }

    [Fact]
    public void ClaudeIsPaidWithAKeyOnlyWhenTheOwnerChoseThat()
    {
        ModelChoice plan = new(ModelKind.Claude), paid = new(ModelKind.Claude, ModelChoice.ClaudeApi);
        Assert.False(plan.Paid);
        Assert.Null(plan.KeyName);
        Assert.True(paid.Paid);
        Assert.Equal("api.anthropic.com", paid.KeyName);
        Assert.Equal((3, 1), (plan.EarlyPlans, paid.EarlyPlans));
        plan.Brains(Path.GetTempPath(), Array.Empty<string>(), null);
        // Never quietly on the plan when the key is gone.
        Assert.Throws<BrainError>(() => paid.Brains(Path.GetTempPath(), Array.Empty<string>(), null));
    }

    /// <summary>The Messages API on this PC, for the real claude.exe without an account. It answers "done", and after that to "slow" nothing more.</summary>
    private sealed class FakeApi : IDisposable
    {
        private readonly HttpListener listener = new();
        private readonly CancellationTokenSource end = new();
        public readonly System.Collections.Concurrent.ConcurrentQueue<JsonElement> Asked = new();
        public string Url { get; }

        public FakeApi()
        {
            var free = new TcpListener(IPAddress.Loopback, 0);
            free.Start();
            Url = $"http://127.0.0.1:{((IPEndPoint)free.LocalEndpoint).Port}";
            free.Stop();
            listener.Prefixes.Add(Url + "/");
            listener.Start();
            _ = Task.Run(async () => { while (true) _ = Answer(await listener.GetContextAsync()); });
        }

        private async Task Answer(HttpListenerContext c)
        {
            try
            {
                if (c.Request.HttpMethod != "POST" || c.Request.Url!.AbsolutePath != "/v1/messages") { c.Response.StatusCode = c.Request.HttpMethod == "HEAD" ? 200 : 404; c.Response.Close(); return; }
                var body = (await JsonDocument.ParseAsync(c.Request.InputStream)).RootElement;
                Asked.Enqueue(body);
                c.Response.ContentType = "text/event-stream"; c.Response.SendChunked = true;
                async Task Say(params string[] events)
                {
                    foreach (var e in events) await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes($"event: {JsonDocument.Parse(e).RootElement.GetProperty("type").GetString()}\ndata: {e}\n\n"));
                    await c.Response.OutputStream.FlushAsync();
                }
                await Say("""{"type":"message_start","message":{"id":"m","type":"message","role":"assistant","model":"m","content":[],"stop_reason":null,"stop_sequence":null,"usage":{"input_tokens":1,"output_tokens":1}}}""",
                    """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""", """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"done\n"}}""");
                if (Last(body).Contains("slow", StringComparison.Ordinal)) await Task.Delay(-1, end.Token);
                await Say("""{"type":"content_block_stop","index":0}""", """{"type":"message_delta","delta":{"stop_reason":"end_turn","stop_sequence":null},"usage":{"output_tokens":2}}""", """{"type":"message_stop"}""");
                c.Response.Close();
            }
            catch (Exception) { /* Claude Code hung up. */ }
        }

        public static string Last(JsonElement body) => body.GetProperty("messages").EnumerateArray().Last(m => m.GetProperty("role").GetString() == "user").GetRawText();
        public void Dispose() { end.Cancel(); listener.Close(); }
    }

    [Fact]
    public async Task TheRealClaudeCodeTakesTheEffortTheInterruptAndANewStart()
    {
        string? claude = null;
        try { claude = ClaudeSession.Executable(); } catch (BrainError) { }
        if (!OperatingSystem.IsWindows() || claude is null) return;
        using var api = new FakeApi();
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "onyx-api-" + Guid.NewGuid().ToString("N"))).FullName;
        // Its own empty settings folder and a made-up key: neither the owner's sign-in nor a real AI.
        var exe = Path.Combine(dir, "claude.cmd");
        File.WriteAllText(exe, $"""
            @echo off
            echo %*>>"{dir}\starts.txt"
            set "ANTHROPIC_BASE_URL={api.Url}"
            set "ANTHROPIC_API_KEY=dummy-not-a-key"
            set "CLAUDE_CONFIG_DIR={dir}\config"
            set "CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC=1"
            set "DISABLE_AUTOUPDATER=1"
            "{claude}" %*
            """.ReplaceLineEndings("\r\n"));
        string[] Starts() => File.ReadAllLines(Path.Combine(dir, "starts.txt"));
        using var s = new ClaudeSession("claude-sonnet-5-6", true, dir, null, exe);
        using var limit = new CancellationTokenSource(30_000);
        async Task Say(string words) => Assert.Equal(new[] { "done" }, await s.Lines(words, null, limit.Token).ToListAsync());

        // The effort goes out right before the turn that it is for.
        await Say("one");
        s.Effort("high");
        await Say("two");
        s.Effort("low");
        await Say("three");
        Assert.Equal(new[] { "low", "high", "low" }, api.Asked.Select(a => a.GetProperty("output_config").GetProperty("effort").GetString()));
        Assert.Contains("--effort low", Assert.Single(Starts()));

        // An interrupted turn is no error, and the process stays.
        using (var cut = new CancellationTokenSource())
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => { await foreach (var _ in s.Lines("slow", null, cut.Token)) cut.Cancel(); });
        await Say("after the cut");
        var interrupted = Task.Run(async () => { await foreach (var _ in s.Lines("slow again", null, limit.Token)) { } });
        while (!FakeApi.Last(api.Asked.Last()).Contains("slow again")) await Task.Delay(10, limit.Token);
        s.Interrupt();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => interrupted);
        await Say("after the interrupt");
        Assert.Single(Starts());

        // A new start holds nothing of all this, though it had no picture and few turns.
        s.Renew();
        await Say("fresh");
        Assert.Equal(2, Starts().Length);
        var said = api.Asked.Last().GetProperty("messages").GetRawText();
        Assert.Contains("fresh", said);
        Assert.DoesNotContain("three", said);
        // Only its first turn so far: that is as clean as a new one, so nothing starts again.
        s.Renew();
        while (!s.Idle) await Task.Delay(10, limit.Token);
        s.Renew();
        await Task.Delay(300);
        Assert.Equal(3, Starts().Length);
    }
}
