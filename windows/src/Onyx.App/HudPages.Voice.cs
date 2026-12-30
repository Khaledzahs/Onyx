using System.Windows;
using System.Windows.Controls;

namespace Onyx.App;

/// <summary>How it speaks to the owner: the right half of the page Audio.</summary>
internal sealed partial class HudPages
{
    private ComboBox voice = null!, megaVoice = null!;
    private TextBlock noticed = null!;
    /// <summary>The lists are being filled, nobody chose anything.</summary>
    private bool fillingVoices;

    private UIElement[] Speaking()
    {
        string[] wits = { "calm", "witty", "butler", "unhinged" };
        var humour = Chips("humour", wits.Select(Capital).ToArray(), Array.IndexOf(wits, settings.Humour), i => { settings.Humour = wits[i]; Keep(); main.Engine.ChangeBrains(); });
        foreach (RadioButton chip in humour.Children) chip.Margin = new Thickness(8, 4, 0, 4);
        voice = Voices("Voice", id =>
        {
            // Two with one voice cannot be told apart, so Mega takes the one that is free now. The line says so.
            if (id == settings.MegaVoice) settings.MegaVoice = settings.Voice;
            settings.Voice = id;
        });
        return
        [
            Ruled(Switch("Spoken replies", null, settings.Speak, on => { settings.Speak = on; Keep(); })),
            Line("Voice", null, voice),
            Line("Humour", Note("How it talks to you, never how it writes for you."), humour),
            Ruled(Switch("New notifications", noticed = Note(""), settings.Notices, on => { settings.Notices = on; Keep(); })),
            Ruled(Switch("Greeting at start", null, settings.Greets, on => { settings.Greets = on; Keep(); })),
        ];
    }

    private ComboBox Voices(string name, Action<string> take)
    {
        var pick = List(name, 260);
        // What it says when there is none left.
        pick.Tag = "A voice of Windows";
        pick.SelectionChanged += (_, _) => { if (!fillingVoices && pick.SelectedItem is ComboBoxItem { Tag: string id }) { take(id); Keep(); RefreshVoices(); } };
        return pick;
    }

    /// <summary>Only the voices that are on this PC, and for Mega not the one of Onyx. In the list of Onyx the voice of Mega is marked.</summary>
    private void RefreshVoices()
    {
        noticed.Text = main.NoticeTrouble ?? "Says who and which app, never what it says.";
        fillingVoices = true;
        try
        {
            static void Fill(ComboBox list, List<(string Id, string Name)> all, string now)
            {
                // An open list must not change under the pointer.
                if (!list.Items.Cast<ComboBoxItem>().Select(i => ((string)i.Tag, (string)i.Content)).SequenceEqual(all))
                {
                    list.Items.Clear();
                    foreach (var (id, name) in all) list.Items.Add(new ComboBoxItem { Content = name, Tag = id });
                }
                // The one that speaks when the chosen one is not there.
                list.SelectedIndex = all.FindIndex(v => v.Id == now) is var at and >= 0 ? at : all.Count - 1;
            }
            var here = HumanVoice.Voices.Where(v => HumanVoice.Offered(v.Id)).ToList();
            // The one that speaks for Onyx, as the list below will show it. The list is filled once, so an open one keeps its place.
            var its = here.Count == 0 || here.Any(v => v.Id == settings.Voice) ? settings.Voice : here[^1].Id;
            Fill(megaVoice, here.Where(v => v.Id != its).ToList(), settings.MegaVoice);
            // Whoever takes it for Onyx gives Mega the other one, so the list says whose it is.
            var theirs = (megaVoice.SelectedItem as ComboBoxItem)?.Tag as string;
            Fill(voice, here.Select(v => v.Id == theirs ? (v.Id, v.Name + " · Mega") : v).ToList(), settings.Voice);
        }
        finally { fillingVoices = false; }
    }
}
