using System.Diagnostics;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>The real <see cref="Engine"/> on its own UI thread, with a scripted PC, its owner and a scripted AI.</summary>
internal sealed class Rig : IDisposable
{
    /// <summary>One second takes 40 ms here. An AI that writes no line gets longer, because a busy PC can hold a check up that long.</summary>
    public static readonly Limits Small = new(PauseMs: 40, BusyPauseMs: 120, SpokenMs: 120, SlackMs: 40, WindowMs: 320, FreshHoldMs: 80, NoAnswerMs: 5000, DoneMs: 24_000, AgainMs: 400);

    private readonly Dispatcher ui;
    private readonly List<(Tell Kind, string Text)> told = new();
    private readonly List<string> shown = new();
    private bool asked;
    private string pill = "";
    public Engine Engine { get; private set; } = null!;
    public FakeDesk Desk { get; }
    public ScriptedBrain Brain { get; }

    /// <summary>What was told at the end of each request.</summary>
    public IReadOnlyList<(Tell Kind, string Text)> Told { get { lock (told) return told.ToList(); } }
    /// <summary>Every text the pill showed, in order.</summary>
    public IReadOnlyList<string> Shown { get { lock (told) return shown.ToList(); } }
    /// <summary>What the pill says now, one line for each job.</summary>
    public IReadOnlyList<string> Lines { get { lock (told) return pill.Split('\n', StringSplitOptions.RemoveEmptyEntries); } }
    /// <summary>A question was open at any moment.</summary>
    public bool Asked { get { lock (told) return asked; } }

    private Rig(FakeDesk desk, ScriptedBrain brain, Settings settings, Limits limits, Func<Brains>? real)
    {
        Desk = desk; Brain = brain;
        desk.Hands.Second = limits.PauseMs;
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            var d = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(d));
            Engine = new Engine(settings, desk, _ => real?.Invoke() ?? brain.Brains(), limits);
            Engine.Changed += () =>
            {
                lock (told)
                {
                    asked |= Engine.Question is not null;
                    // From two jobs on each has a line, and the status is only what is said besides them.
                    var said = Engine.Visible && Engine.Status.Length > 0 ? new[] { Engine.Status } : Array.Empty<string>();
                    pill = string.Join('\n', Engine.Lines.Count > 1 ? said.Concat(Engine.Lines.Select(l => $"{l.Label}: {l.Says}")) : said);
                    if (pill.Length > 0 && shown.LastOrDefault() != pill) shown.Add(pill);
                }
            };
            Engine.Told += (kind, text) => { lock (told) told.Add((kind, text)); };
            ready.SetResult(d);
            Dispatcher.Run();
        }) { IsBackground = true, Name = "rig" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ui = ready.Task.GetAwaiter().GetResult();
        // As Program.cs passes on what the hooks report.
        desk.Hands.Touched += escape => ui.BeginInvoke(() => Engine.Touched(escape));
        desk.Came += window => ui.BeginInvoke(() => { Engine.LastApp = window; Engine.Woke(window); });
    }

    /// <param name="real">The app's own sessions in place of the scripted ones, for checks that read what they send.</param>
    public static async Task<Rig> Start(FakeDesk desk, ScriptedBrain brain, Settings? settings = null, Limits? limits = null, Func<Brains>? real = null)
    {
        var rig = new Rig(desk, brain, settings ?? new Settings(), limits ?? Small, real);
        await await rig.ui.InvokeAsync(rig.Engine.StartAsync);
        return rig;
    }

    /// <summary>Runs on the engine's thread.</summary>
    public Task Do(Action<Engine> action) => ui.InvokeAsync(() => action(Engine)).Task;
    public Task<T> Get<T>(Func<Engine, T> read) => ui.InvokeAsync(() => read(Engine)).Task;

    /// <summary>The owner says something. What it starts goes on while the story does.</summary>
    // Hands-free always tells when a voice began. Here that is now.
    public Task Hear(string words, bool openMic = false) => Do(e => e.Heard(words, openMic: openMic, times: openMic && Stopwatch.GetTimestamp() is var now ? new Times(now, now, null, null, null, true) : null));

    /// <summary>The owner says something, and everything it starts comes to an end.</summary>
    public async Task Say(string words, bool openMic = false)
    {
        await Hear(words, openMic);
        await Idle();
    }

    public Task Idle() => Until(e => !e.Running, "the request to end");

    /// <summary>The line of one job on the pill says this, or did since the call.</summary>
    public Task Until(string job, string says)
    {
        var from = Shown.Count;
        bool Says(IEnumerable<string> lines) => lines.Any(l => l.Contains(job, StringComparison.Ordinal) && l.Contains(says, StringComparison.Ordinal));
        return Until(_ => Says(Lines) || Says(Shown.Skip(from).SelectMany(s => s.Split('\n'))), $"“{job}” to say “{says}”");
    }

    public async Task Until(Func<Engine, bool> happened, string what, int seconds = 20)
    {
        var clock = Stopwatch.StartNew();
        while (!await Get(happened))
        {
            if (clock.Elapsed.TotalSeconds > seconds) throw new TimeoutException($"waited {seconds} s for {what}; the pill says “{await Get(e => e.Status)}”; done so far: {string.Join(", ", Desk.Did)}");
            await Task.Delay(10);
        }
    }

    public void Dispose()
    {
        ui.Invoke(Engine.Shutdown);
        ui.BeginInvokeShutdown(DispatcherPriority.Normal);
    }
}
