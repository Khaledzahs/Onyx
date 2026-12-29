using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Onyx.App;

/// <summary>How the microphone listens and what it does right now, all in one place under the box to type in. And below it the test session.</summary>
internal sealed partial class Deck
{
    private ModePick pick = null!;
    private Caps micSays = null!;
    private Lamp micLamp = null!;
    private LevelBar level = null!;
    private TextBlock key = null!, device = null!, why = null!, testSays = null!, testTrouble = null!;
    private Button hold = null!, mute = null!, retry = null!, record = null!, missed = null!, save = null!, goOn = null!;
    private Grid testRuns = null!;
    private Button testFolder = null!;
    private bool holding;

    private StackPanel MicPart()
    {
        pick = new ModePick("console", main.Settings.OpenMic, on => main.SetOpenMic(on, "the dashboard")) { Margin = new Thickness(0, 8, 0, 0) };
        foreach (RadioButton r in pick.Children) (r.FontSize, r.MinHeight) = (12.5, 28);
        micSays = new Caps("", 12.5);
        AutomationProperties.SetLiveSetting(micSays, AutomationLiveSetting.Polite);
        level = new LevelBar { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        var line = new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { Docked(micLamp = new Lamp { Margin = new Thickness(-4, 0, 5, 0) }, Dock.Left), Docked(micSays, Dock.Left), Docked(retry = Press("Try again", "Try the microphone again", main.RetryMic), Dock.Right), level } };
        device = Text("", 11, Look.Soft);
        (device.TextWrapping, device.TextTrimming, device.Margin) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, new Thickness(0, 3, 0, 0));
        // Two lines are always there, so nothing below jumps when it has something to say.
        why = Text("", 12);
        (why.Height, why.TextTrimming, why.Margin) = (31, TextTrimming.CharacterEllipsis, new Thickness(0, 2, 0, 6));
        (retry.MinHeight, retry.Padding, retry.Margin) = (22, new Thickness(7, 0, 7, 0), new Thickness(4, -4, 0, -4));
        hold = Act(Microphone, "HOLD TO TALK", "Hold to talk", Look.Shade("Live"), () => Held(!holding));
        hold.Margin = new Thickness(0, 0, 0, 6);
        AutomationProperties.SetHelpText(hold, "Hold it while you speak and let go to send. A screen reader presses it once to begin and once to send.");
        // Pressed until it is let go, wherever the pointer is by then. Taken away by Windows it counts for nothing.
        Stylus.SetIsPressAndHoldEnabled(hold, false);
        hold.PreviewMouseLeftButtonDown += (_, e) => { hold.Focus(); if (hold.CaptureMouse()) Held(true); e.Handled = true; };
        hold.PreviewMouseLeftButtonUp += (_, e) => { Held(false); hold.ReleaseMouseCapture(); e.Handled = true; };
        hold.LostMouseCapture += (_, _) => Release();
        hold.PreviewKeyDown += (_, e) => { if (e.Key != Key.Space) return; if (!e.IsRepeat) Held(true); e.Handled = true; };
        hold.PreviewKeyUp += (_, e) => { if (e.Key != Key.Space) return; Held(false); e.Handled = true; };
        hold.LostKeyboardFocus += (_, _) => Release();
        mute = Act(Microphone, "MUTE", "Mute", Look.Accent, () => main.SetMuted(!main.Settings.Muted, "the dashboard"));
        var stop = Act(Halt, "INTERRUPT", "Interrupt", Look.Shade("Halt"), main.StopAll);
        (stop.ToolTip, stop.Margin) = ("Stops what Onyx says and does (Esc)", new Thickness(6, 0, 0, 0));
        return new StackPanel
        {
            Children =
            {
                pick, line, device, why, hold,
                new Grid { ColumnDefinitions = { new(), new() }, Children = { mute, At(stop, 0, 1) } },
            },
        };
    }

    private void Held(bool down)
    {
        if (down == holding) return;
        holding = down;
        main.Hold(down);
        RefreshMic();
    }

    /// <summary>The window lost the keyboard or the pointer in the middle of a hold: nothing of it is sent.</summary>
    private void Release()
    {
        if (!holding) return;
        holding = false;
        main.Hold(false, true);
        RefreshMic();
    }

    private void RefreshMic()
    {
        var (m, s) = (main.Microphone, main.Settings);
        pick.OpenMic = s.OpenMic;
        key.Text = s.OpenMic ? "" : $"HOLD {s.HotkeyName}".ToUpperInvariant();
        (micSays.Text, micSays.Foreground, micLamp.Of) = (m.Title.ToUpperInvariant(), MicLook.Of(m), MicLook.Of(m));
        AutomationProperties.SetName(micSays, "Microphone: " + m.Title);
        level.Show(main.Level, m.Live);
        device.Text = HudPages.Using(main.MicInUse);
        device.ToolTip = device.Text;
        (why.Text, why.ToolTip, why.Foreground) = (m.Why, m.Why.Length > 0 ? m.Why : null, m.Live || m.Why.Length == 0 ? Look.Soft : Look.Warn);
        (retry.Visibility, level.Visibility) = m.Retry ? (Visibility.Visible, Visibility.Collapsed) : (Visibility.Collapsed, Visibility.Visible);
        // It is no use in Open Mic. While it is down it stays, or nobody could let it go.
        hold.Visibility = s.OpenMic && !holding ? Visibility.Collapsed : Visibility.Visible;
        Say(hold, holding ? "LET GO TO SEND" : "HOLD TO TALK");
        if (s.Muted != (AutomationProperties.GetName(mute) == "Unmute"))
        {
            Say(mute, s.Muted ? "UNMUTE" : "MUTE");
            AutomationProperties.SetName(mute, s.Muted ? "Unmute" : "Mute");
            Paint(mute, s.Muted ? Look.Warn : Look.Accent);
        }
    }

    // ---- the test session ------------------------------------------------------------------------------------------

    private StackPanel TestPart()
    {
        record = Act(Round, "RECORD TEST SESSION", "Record test session", Look.Soft, () => Fly(open == Consent ? null : Consent));
        openers[Consent] = record;
        var folder = Sign(Folder, "Open recordings folder", main.OpenTests);
        folder.Height = 30;
        testFolder = folder;
        testSays = Small("", 12, Look.Shade("Halt"));
        testSays.TextTrimming = TextTrimming.CharacterEllipsis;
        testSays.Margin = new Thickness(0, 0, 0, 4);
        missed = Act(Flag, "MISSED", "Mark missed command", Look.Accent, main.MarkMissed);
        missed.ToolTip = "Marks the moment: you said something and nothing came of it (Ctrl+Alt+M, in any app)";
        goOn = Act(Round, "RESUME", "Resume recording", Look.Shade("Live"), main.ResumeTest);
        save = Act(Halt, "STOP & SAVE", "Stop and save", Look.Shade("Halt"), () => _ = main.StopTest());
        save.Margin = new Thickness(6, 0, 0, 0);
        testRuns = new Grid
        {
            RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } }, ColumnDefinitions = { new() { Width = new GridLength(4, GridUnitType.Star) }, new() { Width = new GridLength(5, GridUnitType.Star) } },
            Children = { testSays, At(missed, 1), At(goOn, 1), At(save, 1, 1) },
        };
        Grid.SetColumnSpan(testSays, 2);
        testTrouble = Text("", 11.5, Look.Warn);
        testTrouble.Margin = new Thickness(0, 4, 0, 0);
        return new StackPanel { Margin = new Thickness(0, 6, 0, 0), Children = { new DockPanel { LastChildFill = true, Children = { Docked(folder, Dock.Right), new Grid { Children = { record, testRuns } } } }, testTrouble } };
    }

    private void RefreshTest()
    {
        var t = main.Test;
        (record.Visibility, testRuns.Visibility) = (t is null ? Visibility.Visible : Visibility.Collapsed, t is null ? Visibility.Collapsed : Visibility.Visible);
        // Its room is needed. While it records the folder is behind the sliders.
        testFolder.Visibility = record.Visibility;
        Title = t is null ? "Onyx" : "● Recording, Onyx";
        (testTrouble.Text, testTrouble.Visibility) = (main.TestTrouble ?? "", main.TestTrouble is null ? Visibility.Collapsed : Visibility.Visible);
        if (t is null) return;
        testSays.Text = "● " + Badge.Says(t) + (main.Marked > 0 ? $", {main.Marked} marked" : "") + (t.Paused is { } stopped ? $", {stopped}" : "");
        (testSays.ToolTip, testSays.Foreground) = (testSays.Text, t.Paused is null ? Look.Shade("Halt") : Look.Warn);
        // After a mute or a lock only the owner lets it go on, and not before the reason is gone.
        (goOn.Visibility, missed.Visibility, goOn.IsEnabled) = (t.Paused is null ? Visibility.Collapsed : Visibility.Visible, t.Paused is null ? Visibility.Visible : Visibility.Collapsed, main.CanResume);
    }

    /// <summary>What the owner has to know before anything is recorded.</summary>
    private Border ConsentPlate()
    {
        TextBlock Says(string words, Brush? of = null) { var t = Text(words, 12.5, of); t.Margin = new Thickness(0, 0, 0, 8); return t; }
        var between = new CheckBox { Content = Text("Also record between holds", 13) };
        AutomationProperties.SetName(between, "Also record between holds");
        var start = Press("Start recording", "Start recording", () => { Fly(null); main.StartTest(between.IsChecked == true); });
        var no = Press("Cancel", "Cancel recording", () => Fly(null));
        (start.Style, start.Margin) = (Look.Prominent, new Thickness(8, 0, 0, 0));
        var folder = Small(Main.TestsFolder, 11);
        (folder.TextWrapping, folder.Margin) = (TextWrapping.Wrap, new Thickness(0, 0, 0, 10));
        return Plate(Consent, HorizontalAlignment.Right, 350, new StackPanel
        {
            Margin = new Thickness(6),
            Children =
            {
                Hud.Head("Record test session"),
                Says("The whole sound of the microphone is recorded, before Onyx decides what to do with it. That includes people nearby and whatever plays in the room."),
                Says("Record alone, or only when everyone near the microphone knows and agrees.", Look.Warn),
                Says((main.Settings.TestMinutes > 0 ? $"It ends by itself after {main.Settings.TestMinutes} minutes. " : "") + "What Onyx and Mega say, what you type and what was understood is kept with it. Nothing is sent anywhere. Mute and locking the PC halt it at once, and only you let it go on."),
                between,
                Says("With Push to Talk this also records what is said while no key is held. Only what you say during a hold reaches the assistant. Without it those moments are marked as missing.", Look.Soft),
                folder,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { no, start } },
            },
        });
    }
}
