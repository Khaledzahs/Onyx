using System.Windows;
using System.Windows.Controls;
using Onyx.Core;

namespace Onyx.App;

/// <summary>The three keys: to talk, to dictate, and to type.</summary>
internal sealed partial class HudPages
{
    private ComboBox talkKey = null!, dictation = null!, typedKeys = null!;
    private TextBlock talkNote = null!;
    private TextBlock typed = null!;
    private Board? board;
    /// <summary>The lists are being filled, nobody chose anything.</summary>
    private bool fillingKeys;

    private StackPanel KeysPage() => Page(Part("Keyboard", Shown()), Part("What they do", hooks, TalkLine(), DictationLine(), TypedLine()));

    /// <summary>The keyboard, with the keys that Onyx has.</summary>
    private Viewbox Shown()
    {
        board = new Board();
        // As wide as the page, large or narrow.
        return new Viewbox { Child = board, Margin = new Thickness(0, 4, 0, 4) };
    }

    private Border TalkLine()
    {
        talkKey = List("Talk key");
        talkKey.SelectionChanged += (_, _) => Chosen(talkKey, id =>
        {
            settings.Hotkey = id;
            // One key cannot do both.
            if (settings.DictateKey == id) settings.DictateKey = "";
        });
        return Line("Talk key", talkNote = Note(""), talkKey);
    }

    private Border DictationLine()
    {
        dictation = List("Dictation key");
        dictation.SelectionChanged += (_, _) => Chosen(dictation, id => settings.DictateKey = id);
        return Line("Dictation key", Note("Hold it and speak, and your words are typed at the cursor. No AI reads them."), dictation);
    }

    private Border TypedLine()
    {
        // As the menu of the icon calls it.
        typedKeys = List("Type a request");
        // What it says while other apps have them all.
        typedKeys.Tag = "None free";
        typedKeys.SelectionChanged += (_, _) => Chosen(typedKeys, id => settings.TypeHotkey = id);
        return Line("Type a request", typed = Note(""), typedKeys);
    }

    private void Chosen(ComboBox from, Action<string> take)
    {
        if (fillingKeys || from.SelectedItem is not ComboBoxItem { Tag: string id }) return;
        take(id);
        Keep();
    }

    private void RefreshKeys()
    {
        fillingKeys = true;
        try
        {
            void Fill(ComboBox list, IEnumerable<(string Id, string Name)> keys, string? now)
            {
                // An open list must not change under the pointer.
                var all = keys.ToList();
                if (!list.Items.Cast<ComboBoxItem>().Select(i => ((string)i.Tag, (string)i.Content)).SequenceEqual(all))
                {
                    list.Items.Clear();
                    foreach (var (id, name) in all) list.Items.Add(new ComboBoxItem { Content = name, Tag = id });
                }
                list.SelectedIndex = all.FindIndex(k => k.Id == now);
            }
            Fill(talkKey, Desktop.TalkKeys.Select(k => (k.Id, Capital(k.Name))), settings.Hotkey);
            // What such a key costs is said only while one is chosen.
            talkNote.Text = "Hold it and speak, let go to send." + (Desktop.Talk(settings.Hotkey).Swallow ? " Caps Lock, the Copilot key and F13 to F24 stop doing their usual job." : "");
            // The keys that work are the chosen ones, not the ones the owner wanted and another app has.
            Fill(typedKeys, Desktop.TypeCombos.Select(c => (c.Id, c.Name)), main.TypeCombo?.Id);
            typed.Text = main.TypeComboText;
            if (welcome) return;
            Fill(dictation, Desktop.TalkKeys.Where(k => k.Id != settings.Hotkey).Select(k => (k.Id, Capital(k.Name))).Prepend(("", "Off")), settings.DictateKey);
            board!.Show(settings.Hotkey, settings.DictateKey, main.TypeCombo?.Id);
        }
        finally { fillingKeys = false; }
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
