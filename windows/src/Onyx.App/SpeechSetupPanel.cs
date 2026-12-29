using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Onyx.Core;
using static Onyx.App.Native;

namespace Onyx.App;

/// <summary>
/// The speech line of the settings and the welcome: how speech is, and behind "Change" what else there is. Cohere mishears the least and needs a graphics card (see the measurements of
/// 2026-12-22 in docs); Parakeet does without one; Whisper is the smallest download.
/// Only the buttons here start a download, never the talk key. It follows <see cref="SpeechSetup.Changed"/> (worker threads).
/// </summary>
internal sealed class SpeechSetupPanel : Border
{
    /// <summary>What Core says too when there is no speech.</summary>
    public const string Missing = "Speech is not set up", Until = "The talk key works once it is.";
    /// <summary>With the size of what the button fetches.</summary>
    public static string Offer(SpeechEngine engine) => $"Set up speech ({SpeechSetup.SizeText(engine)})";

    private readonly Main main;
    private readonly TextBlock state = new() { Foreground = Look.Soft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
    /// <summary>The engine that is on, beside "Change". On a usual day that is all the line says.</summary>
    private readonly TextBlock engine = new() { Foreground = Look.Soft, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 0, 0) };
    private readonly TextBlock stage = new() { Foreground = Look.Soft, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar bar = new() { Minimum = 0, Maximum = 100, Margin = new Thickness(0, 14, 0, 0) };
    private readonly Button setup = new() { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0), Style = Look.Prominent };
    private readonly Button retry = new() { Content = "Try again", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
    private readonly Button cancel = new() { Content = "Cancel", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
    private static readonly SpeechEngine[] Engines = { SpeechEngine.Parakeet, SpeechEngine.Whisper, SpeechEngine.Cohere };
    private static readonly string[] Languages = { "en", "ar", "auto" };
    private readonly StackPanel engines;
    private readonly WrapPanel whisperChips;
    private readonly WrapPanel languageChips;
    private readonly StackPanel choices = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 16, 0, 0) };
    private readonly Button change = new() { Content = "Change", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 0, 0) };
    private CancellationTokenSource? install;

    /// <param name="saved">A choice was changed and kept.</param>
    public SpeechSetupPanel(Main main, Action saved)
    {
        this.main = main;
        var s = main.Settings;
        void Keep() { main.Save(); saved(); }
        (BorderBrush, BorderThickness, Padding) = (Look.Shade("Track"), new Thickness(0, 0, 0, 1), new Thickness(0, 10, 0, 10));
        var title = new TextBlock { Text = "Speech engine", FontFamily = Look.Head, FontSize = 16.5 };
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        AutomationProperties.SetName(change, "Change the speech engine");
        change.Click += (_, _) =>
        {
            var open = choices.Visibility != Visibility.Visible;
            (choices.Visibility, change.Content) = open ? (Visibility.Visible, "Close") : (Visibility.Collapsed, "Change");
            if (open) Look.Come(choices, 0);
        };
        DockPanel.SetDock(change, Dock.Right); DockPanel.SetDock(engine, Dock.Right);
        Child = new StackPanel { Children = { new DockPanel { Children = { change, engine, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, state } } } }, setup, retry, bar, stage, cancel, choices } };
        engines = HudPages.Rows("engine", new[] { ("Parakeet", "English. Needs no graphics card."), ("Whisper", "English. The smallest download."), ("Cohere", "The most accurate. English and Arabic. Needs a graphics card.") }, Array.IndexOf(Engines, SpeechSetup.Preferred), i =>
        {
            var next = Engines[i];
            // An old failure of another engine must not stay on show, and a failed one gets a fresh try.
            SpeechSetup.Retry(next);
            SpeechSetup.Preferred = next;
            s.Engine = next.ToString().ToLowerInvariant();
            Keep();
            // Cohere is a large download: it waits for its own button.
            if (next != SpeechEngine.Cohere && !SpeechSetup.Installed(next)) Start(next);
        });
        choices.Children.Add(engines);
        languageChips = HudPages.Chips("speechLanguage", new[] { "English", "Arabic", "Either (it decides)" }, Math.Max(0, Array.IndexOf(Languages, s.SpeechLanguage)), i =>
        {
            s.SpeechLanguage = SpeechSetup.Language = Languages[i];
            Keep();
        });
        languageChips.Margin = new Thickness(0, 10, 0, 0);
        choices.Children.Add(languageChips);
        whisperChips = HudPages.Chips("speech", new[] { "Whisper: fast (base.en)", "Whisper: more accurate (small.en)" }, s.Speech == "small.en" ? 1 : 0, i =>
        {
            s.Speech = i == 1 ? "small.en" : "base.en";
            SpeechSetup.WhisperModel = s.Speech;
            Keep();
        });
        whisperChips.Margin = new Thickness(0, 10, 0, 0);
        choices.Children.Add(whisperChips);
        choices.Children.Add(HudPages.Note("Speech is turned into text on this PC. Audio never leaves it."));
        setup.Click += (_, _) => Start();
        retry.Click += (_, _) => Start();
        cancel.Click += (_, _) => SpeechSetup.Cancel();
        Loaded += (_, _) => { SpeechSetup.Changed -= OnChanged; SpeechSetup.Changed += OnChanged; Refresh(); };
        Unloaded += (_, _) => SpeechSetup.Changed -= OnChanged;
        Refresh();
    }

    /// <summary>Called on worker threads.</summary>
    private void OnChanged() => Dispatcher.BeginInvoke(Refresh);

    /// <summary>Stops listening for changes; the window calls this when it closes.</summary>
    public void Detach() => SpeechSetup.Changed -= OnChanged;

    /// <summary>Sets up the chosen engine, or tries it once more.</summary>
    public void Start() => Start(SpeechSetup.Preferred);

    private async void Start(SpeechEngine engine)
    {
        install?.Dispose();
        install = new CancellationTokenSource();
        try
        {
            await SpeechSetup.StartInstall(engine, new Progress<SpeechProgress>(_ => Refresh()), install.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is OnyxError) { }
        catch (Exception e) { Log("speech setup", e); }
        Refresh();
    }

    private static string EngineName(SpeechEngine e) => e.ToString();

    public void Refresh()
    {
        var st = SpeechSetup.Status;
        var pref = st.Preferred;
        var prefInstalled = st.Installed(pref);
        var busy = st.Installing is not null;
        var ready = st.Active == pref;
        var errorText = busy ? null : st.Error;

        state.Text = errorText ?? (busy ? $"Setting up {EngineName(st.Installing!.Engine)} speech." : ready ? $"{EngineName(pref)} speech is on."
            : st.Active is { } a ? $"{EngineName(a)} speech is on. {EngineName(pref)} is not set up yet."
            : Missing + ". " + Until);
        state.Foreground = errorText is not null || (st.Active is null && !busy) ? Look.Warn : Look.Soft;
        engine.Text = ready && !busy && errorText is null ? EngineName(pref) : "";
        state.Visibility = engine.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;

        setup.Content = st.Active is null ? Offer(pref) : $"Set up {EngineName(pref)} ({SpeechSetup.SizeText(pref)})";
        setup.Visibility = !prefInstalled && !busy && errorText is null ? Visibility.Visible : Visibility.Collapsed;
        retry.Visibility = errorText is not null ? Visibility.Visible : Visibility.Collapsed;

        bar.Visibility = stage.Visibility = cancel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        if (st.Installing is { } p)
        {
            bar.IsIndeterminate = p.Stage != SpeechStage.Downloading;
            bar.Value = p.Fraction * 100;
            stage.Text = p.Stage switch
            {
                SpeechStage.Downloading => $"Downloading {(int)(p.Fraction * 100)}%",
                SpeechStage.Checking => "Checking",
                SpeechStage.Unpacking => "Unpacking",
                SpeechStage.Loading => "Loading",
                SpeechStage.Ready => "Ready",
                _ => "Working",
            };
        }

        engines.IsEnabled = !busy;
        whisperChips.Visibility = pref == SpeechEngine.Whisper ? Visibility.Visible : Visibility.Collapsed;
        languageChips.Visibility = pref == SpeechEngine.Cohere ? Visibility.Visible : Visibility.Collapsed;
    }
}
