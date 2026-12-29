using System.Windows;
using System.Windows.Controls;
using Onyx.Core;
using static Onyx.App.Native;

namespace Onyx.App;

/// <summary>The page Audio: what it hears with, and beside that how it speaks (HudPages.Voice.cs).</summary>
internal sealed partial class HudPages
{
    private const string NoMicrophone = "No microphone found", PlugOneIn = "Plug one in, or let desktop apps use the microphone in Windows Settings, Privacy, Microphone.";
    private TextBlock mic = null!;
    private ComboBox micPick = null!;
    private Button micMend = null!;
    private bool fillingMics;

    private StackPanel AudioPage() => Page(new Side(0.5, Part("Listening", MicLine(), OnlyMeLine(), speech), Part("Speaking", Speaking())));

    /// <summary>In both of the owner's languages, for that is how they talk to it.</summary>
    private const string ReadAloud = "Read this aloud, as you talk to me, and again from the top until I say that I have it:\n"
        + "“Good morning. Open the calendar and tell me what I have planned this week. I would rather take the long way home, the weather is so nice today. "
        + "Can you find the message I wrote yesterday and read it back to me?”\n“صباح الخير، افتحيلي اليوتيوب وحطيه على الشاشة التانية. كم الساعة الحين، وشنو عندي اليوم؟ خلاص، بعدين نكمل.”";
    private TextBlock onlyMe = null!;
    private Button learn = null!;

    private UIElement OnlyMeLine()
    {
        learn = Press("Learn my voice", () => { main.LearnVoice(); RefreshOnlyMe(); });
        learn.VerticalAlignment = VerticalAlignment.Center;
        // Only the slot of the switch, beside the button: the line has its name already.
        var only = Switch("Only my voice", null, settings.OnlyMe, on => { settings.OnlyMe = on; Keep(); RefreshOnlyMe(); });
        only.Content = null;
        return Line("Only my voice", onlyMe = Note(""), new StackPanel { Orientation = Orientation.Horizontal, Children = { learn, only } });
    }

    internal void RefreshOnlyMe()
    {
        var own = main.Own;
        learn.IsEnabled = own.Can;
        learn.Content = main.Learning is not null ? "Cancel" : own.Key is not null ? "Learn it again" : "Learn my voice";
        onlyMe.Text = main.Learning is { } share ? $"{ReadAloud}\n{share:P0} heard."
            : main.LessonTrouble ?? own.Trouble
            ?? (!own.Can ? "The voice model is not on this PC, so I hear everybody."
            : own.Key is not { } key ? "I don't know your voice yet, so I hear everybody. Press the button and read a few lines aloud. It stays on this PC."
            : settings.OnlyMe ? $"I listen only to you, with the talk key too. Learned on {key.At:d MMMM}." : "Off: I hear everybody.");
        onlyMe.Foreground = main.Learning is null && (main.LessonTrouble ?? own.Trouble) is not null ? Look.Warn : Look.Soft;
    }

    private Border MicLine()
    {
        micPick = List("Microphone", 260);
        micPick.SelectionChanged += (_, _) =>
        {
            if (fillingMics || micPick.SelectedItem is not ComboBoxItem { Tag: var tag }) return;
            main.SetMic(tag as string);
            saved.Draw();
        };
        micMend = Press("Open privacy settings", MicrophoneSettings);
        return Line("Microphone", mic = Note(""), new Grid { Children = { micPick, micMend } });
    }

    private static void MicrophoneSettings() => Apps.Shell("ms-settings:privacy-microphone");

    private void RefreshMic()
    {
        List<MicDevice> devices = new();
        try { devices = main.MicDevices(); } catch (Exception ex) { Log("mic list", ex); }
        microphones = devices.Count;
        fillingMics = true;
        try
        {
            micPick.Items.Clear();
            micPick.Items.Add(new ComboBoxItem { Content = "Windows default", Tag = null });
            foreach (var d in devices) micPick.Items.Add(new ComboBoxItem { Content = d.Name, Tag = d.Id });
            var saved = main.Settings.MicDevice;
            var at = saved is null ? 0 : micPick.Items.Cast<ComboBoxItem>().ToList().FindIndex(i => i.Tag as string == saved);
            micPick.SelectedIndex = Math.Max(0, at);
        }
        finally { fillingMics = false; }
        (micPick.Visibility, micMend.Visibility) = microphones == 0 ? (Visibility.Collapsed, Visibility.Visible) : (Visibility.Visible, Visibility.Collapsed);
        mic.Foreground = microphones == 0 ? Look.Warn : Look.Soft;
        RefreshHears();
    }

    /// <summary>What keeps it from hearing: another microphone may mend it. What the speech engine lacks stands in its own line. On a usual day there are no words, and no room for them.</summary>
    private void RefreshHears()
    {
        mic.Text = microphones == 0 ? NoMicrophone + ". " + PlugOneIn
            : main.Microphone is { Does: MicDoes.Unavailable or MicDoes.Reconnecting, Why: var why } ? why : main.MicInUse is { Instead: true } now ? "In use: " + Using(now) + "." : "";
        mic.Visibility = mic.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
}
