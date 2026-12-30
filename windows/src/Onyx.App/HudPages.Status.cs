using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Onyx.Core;

namespace Onyx.App;

/// <summary>The page Status: how Onyx is now, what it needs, and how it listens.</summary>
internal sealed partial class HudPages
{
    private readonly DispatcherTimer beat = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private Orb orb = null!;
    private TextBlock state = null!, talk = null!;
    private ModePick mode = null!;
    private CheckBox mute = null!;
    private TextBlock listens = null!;
    private Button again = null!;
    private StackPanel needs = null!;
    private Odometer count = null!, pace = null!;
    /// <summary>On every other page: what is wrong, in one line, and what mends it.</summary>
    private Border need = null!;
    private string needed = "", told = "";
    private int microphones = -1;

    /// <summary>Its orb stands still while something covers the console, and goes on after it.</summary>
    public void Still(bool covered) => beat.IsEnabled = !covered && live && orb.IsVisible && Look.Motion();

    private Orb Ball(double radius)
    {
        orb = new Orb(radius);
        // Only while someone can see it.
        orb.IsVisibleChanged += (_, _) => beat.IsEnabled = live && orb.IsVisible && Look.Motion();
        return orb;
    }

    private StackPanel StatusPage()
    {
        needed = "";
        state = new TextBlock { FontFamily = Look.Head, FontSize = 19, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(state, AutomationLiveSetting.Polite);
        talk = Note("");
        needs = new StackPanel();
        (count, pace) = (new Odometer(30, 3, 0), new Odometer(30, 3, 1));
        static StackPanel Counter(Odometer figures, string label) => new() { Margin = new Thickness(0, 4, 38, 0), Children = { figures, new Caps(label, 12, Look.Soft) { Margin = new Thickness(1, 3, 0, 0) } } };
        var ball = Ball(52);
        ball.Margin = new Thickness(0, 0, 28, 8);
        return Page(
            Part("State", new WrapPanel { Children = { ball, new StackPanel { Width = 330, VerticalAlignment = VerticalAlignment.Center, Children = { state, talk, needs } } } }),
            new Side(0.5, Part("Microphone", ModeLine(), MuteLine()), Part("Requests", new WrapPanel { Children = { Counter(count, "REQUESTS DONE"), Counter(pace, "SECONDS EACH") } })));
    }

    /// <summary>
    /// The choice that is used most, so it stands on the first page of the settings. The console, the tray and "stop listening" change it too, and Refresh
    /// sets it then: only a real change is passed on. What the microphone does with it right now stands under it.
    /// </summary>
    private Border ModeLine()
    {
        mode = new ModePick("status", settings.OpenMic, on =>
        {
            if (settings.OpenMic == on) return;
            main.SetOpenMic(on);
            Mark();
            // From the choice over the whole window.
            if (on) ink.Run(mode.TranslatePoint(new Point(mode.ActualWidth * 0.75, mode.ActualHeight / 2), ink));
        }) { Margin = new Thickness(0, 10, 0, 4) };
        listens = Note("");
        again = Press("Try again", main.RetryMic);
        (again.Margin, again.Visibility) = (new Thickness(0, 8, 0, 0), Visibility.Collapsed);
        return Ruled(new StackPanel { Children = { Named("How it listens", Note("Push to Talk: only while you hold the talk key. Open Mic: all the time, no name needed.")), mode, listens, again } });
    }

    private Border MuteLine() => Ruled(mute = Switch("Mute", Note("Closes the microphone in both modes, until you take it back."), settings.Muted, on => { if (on == settings.Muted) return; main.SetMuted(on, "the settings"); Mark(); }));

    /// <summary>The microphone that is open, for the line under its state.</summary>
    internal static string Using((string? Name, bool Instead) mic) => mic.Name is null ? "" : mic.Instead ? $"{mic.Name}, because the chosen one is not there" : mic.Name;

    /// <summary>What does not work, a few words about it, the button that mends it, and the page where a line of its own says so too.</summary>
    private IEnumerable<(string Wrong, string Words, string Button, Action Mend, string Page)> Needs()
    {
        var e = main.Engine;
        if (settings.Trouble is { } trouble) yield return ("Your changes are not saved", trouble + " They hold only until Onyx closes.", "Try again", () => { Keep(); Refresh(); }, "");
        if (!e.ClaudeReady && !Checking) yield return ((settings.Model.Kind == ModelKind.Claude ? "Claude" : "The AI") + " is not ready", e.Claude, "Check again", () => { Take("Mind"); _ = e.CheckClaude(); }, "Mind");
        var st = SpeechSetup.Status;
        void SetUp() { Take("Audio"); speech.Start(); }
        if (st.Active is null && st.Installing is null) yield return st.Error is { } failed ? ("Speech does not work", failed, "Try again", SetUp, "Audio") : (SpeechSetupPanel.Missing, SpeechSetupPanel.Until, SpeechSetupPanel.Offer(st.Preferred), SetUp, "Audio");
        if (microphones == 0) yield return (NoMicrophone, PlugOneIn, "Open privacy settings", MicrophoneSettings, "Audio");
        if (main.HooksProblem is { } wrong) yield return ("The keys do not work", wrong, "Quit Onyx", () => Application.Current.Shutdown(), "Keys");
    }

    private bool Checking => main.Engine.Claude.StartsWith("Checking", StringComparison.Ordinal);

    private void RefreshStatus()
    {
        mode.OpenMic = settings.OpenMic;
        mute.IsChecked = settings.Muted;
        var hears = main.Microphone;
        listens.Text = $"{hears.Title}. {hears.Why} {Using(main.MicInUse)}".Trim();
        again.Visibility = hears.Retry ? Visibility.Visible : Visibility.Collapsed;
        var e = main.Engine;
        var all = Needs().ToList();
        // Only a change builds it anew: else the button that has the keyboard would lose it.
        if (string.Join('\n', all.Select(n => n.Wrong + n.Words + n.Button)) is var now && now != needed)
        {
            needed = now;
            needs.Children.Clear();
            foreach (var (wrong, words, button, mend, _) in all)
            {
                // The first one is the headline of the page already.
                var first = needs.Children.Count == 0;
                if (!first) needs.Children.Add(new Border { Child = Named(wrong, Note(words)), Margin = new Thickness(0, 20, 0, 0) });
                var press = Press(button, mend);
                press.Margin = new Thickness(0, 13, 0, 0);
                if (first) press.Style = Look.Prominent;
                needs.Children.Add(press);
            }
        }
        (state.Text, var face) = all.Count > 0 ? (all[0].Wrong, Face.Wrong)
            : e.Question is not null ? ("Waiting for your answer", Face.Asks)
            : e.Running ? ("Working", Face.Works)
            : e.Listening ? ("Listening to you", Face.Hears)
            : SpeechSetup.Status.Installing is not null ? ("Setting up speech", Face.Works)
            : Checking ? ("Waking up", Face.Works)
            : (hears.Title, hears.Does is MicDoes.Unavailable ? Face.Wrong : Face.Hears);
        talk.Text = all.Count > 0 ? all[0].Words : SpeechSetup.Status.Active is null ? "The talk key works when this is done." : (hears.Why + " Esc stops a request.").Trim();
        orb.Show(face);
        if (!beat.IsEnabled) orb.Move(0, null);

        var (done, seconds) = e.Tally;
        (count.Value, pace.Value) = (done, done == 0 ? 0 : seconds / done);
        AutomationProperties.SetName(count, $"{count.Says} requests done");
        AutomationProperties.SetName(pace, $"{pace.Says} seconds each");
    }

    /// <summary>Status says it all, and larger. The page that mends it has a line for it.</summary>
    private void RefreshNeed()
    {
        // By the page, not by the place: Keys is beside Audio and has no line for speech.
        var here = places[page].Tabs[tab[page]].Name;
        var first = here == "Status" ? default : Needs().FirstOrDefault(n => n.Page != here);
        need.Visibility = first.Wrong is null ? Visibility.Collapsed : Visibility.Visible;
        // Only a change builds it anew: else its button would lose the keyboard.
        if (first.Wrong + first.Button is var now && now == told && need.Child is not null) return;
        told = now;
        if (first.Wrong is not { } wrong) { need.Child = null; return; }
        var press = Press(first.Button, first.Mend);
        DockPanel.SetDock(press, Dock.Right);
        var dot = new System.Windows.Shapes.Ellipse { Fill = Look.Warn, Width = 6, Height = 6, Margin = new Thickness(0, 1, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        var words = new TextBlock { Text = wrong, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        need.Child = Notice(new DockPanel { Children = { press, dot, words } });
    }

    /// <summary>A plate for what has to be seen now, whatever the page is.</summary>
    private static Cut Notice(UIElement holds) => new()
    {
        Background = Look.Shade("List"), BorderBrush = Look.Shade("Rim"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10, 0, 10, 0), Padding = new Thickness(18, 8, 10, 8), Child = holds,
    };
}
