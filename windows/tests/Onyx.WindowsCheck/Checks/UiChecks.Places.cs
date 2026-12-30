using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>The places of the console and their nine pages: each page has one subject and fits its room, and nothing stands in two of them. Every name and task here is made up.</summary>
internal sealed partial class UiChecks
{
    private static async Task Places(Headless on, string pictures)
    {
        static bool Tab(RadioButton r) => r.GroupName.StartsWith("onyx-tab-", StringComparison.Ordinal);

        await on.Story("the header of the console has five places, Memory and Settings have their pages as tabs in the heading, and each place opens on the tab that was used last", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                var pageOf = new HudPages(owner.Main, false);
                var content = (FrameworkElement)pageOf.Content;
                Again(content);
                List<RadioButton> Tabs() => All<RadioButton>(content).Where(r => Tab(r) && Seen(r)).ToList();
                string Chosen() => string.Join(", ", Tabs().Where(r => r.IsChecked == true).Select(AutomationName));
                var deck = new Deck(owner.Main);
                var rail = new[] { "Setup", "Controls", "Full screen (F11)", "Minimise", "Close" };
                var header = (Grid)VisualTreeHelper.GetParent(All<Horizon>(deck.Content).Single());
                Same(rail, All<Button>(header).Select(b => AutomationName(b).Split(',')[0]), "the header");
                deck.Close();
                foreach (var place in Leaves.Select(l => l.Place).Distinct())
                {
                    GoTo(content, place);
                    var pages = Leaves.Where(l => l.Place == place).Select(l => l.Page).ToArray();
                    // A place with one page has no tabs, and its name is the heading.
                    Same(pages.Length == 1 ? [] : pages, Tabs().Select(AutomationName), "the tabs of " + place);
                    Expect(At(content) == (pages.Length == 1 ? place : $"{place}, {pages[0]}"), $"the heading of {place} is “{At(content)}”");
                    Expect(Chosen() == (pages.Length == 1 ? "" : pages[0]), $"{place} opens on “{Chosen()}”");
                }
                To(content, "Facts"); To(content, "Keys");
                // To the sphere, and back.
                pageOf.Leave(); pageOf.Back();
                GoTo(content, "Memory");
                Expect(Chosen() == "Facts" && All<TextBox>(content).Any(b => AutomationName(b) == "New fact"), $"Memory comes back on “{Chosen()}”");
                GoTo(content, "Settings");
                Expect(Chosen() == "Keys" && All<Board>(content).Any(), $"Settings comes back on “{Chosen()}”");

                // The tabs are the heading: its letters, in one line that begins where the panels of the page begin. The chosen one is in ink on a flat bar of the accent, the others are soft.
                To(content, "Names");
                var size = Lay(content, Wide, High);
                var tabs = Tabs();
                var words = tabs.Select(t => All<Caps>(t).Single()).ToList();
                // The console has the buttons of the window; beside the tabs only the one for the logs is left.
                var (edge, far) = (Place(All<ScrollViewer>(content).First(s => s.TemplatedParent is null), content).Left, Place(Find<Button>(content, "Open logs folder"), content).Left);
                Expect(words.All(c => Place(c, content).Top == Place(words[0], content).Top) && Math.Abs(Place(words[0], content).Left - edge) < 1 && Place(tabs[^1], content).Right < far, $"the tabs stand at {string.Join(", ", words.Select(c => Place(c, content)))}, the page begins at {edge} and the button for the logs at {far}");
                Expect(tabs.Count(t => t.IsChecked == true) == 1, $"{tabs.Count(t => t.IsChecked == true)} tabs are chosen, not one");
                foreach (var t in tabs)
                {
                    var (on, bar, word) = (t.IsChecked == true, (FrameworkElement)t.Template.FindName("on", t), Place(All<Caps>(t).Single(), content));
                    Expect(((SolidColorBrush)t.Foreground).Color == ((SolidColorBrush)(on ? Look.Ink : Look.Soft)).Color && bar.Opacity == (on ? 1 : 0), $"{AutomationName(t)} is {(on ? "chosen" : "not chosen")} and does not look so");
                    var at = Place(bar, content);
                    Expect(at.Height <= 3 && at.Top >= word.Bottom && Math.Abs(at.Left - word.Left) < 1 && Math.Abs(at.Right - word.Right) < 1 && ((SolidColorBrush)((Cut)bar).Background).Color == ((SolidColorBrush)Look.Accent).Color, $"the bar of {AutomationName(t)} is at {at}, under a word at {word}");
                }
                // Last, for another window takes the chosen tab from this one, which was never shown.
                // A place with one page has its name there, as large and at the same spot, so nothing jumps between the places.
                var core = (FrameworkElement)Window(owner, "Mind").Content;
                var lone = All<Caps>(core).Single(h => Seen(h) && System.Windows.Automation.AutomationProperties.GetHeadingLevel(h) == System.Windows.Automation.AutomationHeadingLevel.Level1);
                Expect(words.All(c => c.ActualHeight == lone.ActualHeight) && (Place(lone, core).TopLeft - Place(words[0], content).TopLeft).Length < 1, $"the heading of Mind stands at {Place(lone, core)}, the first tab at {Place(words[0], content)}");
                Expect(Place(All<ScrollViewer>(core).First(s => s.TemplatedParent is null), core).Top == Place(All<ScrollViewer>(content).First(s => s.TemplatedParent is null), content).Top, "the page begins higher under a name than under tabs");
                Whole("the tabs", content, size);
                // In a narrow room the line of tabs breaks, and still none of them is cut or runs under the button for the logs.
                size = Lay(content, 700, High);
                Expect(Tabs().Select(t => Place(t, content)).ToList() is var narrow && narrow.All(t => t.Right < size.Width && (t.Bottom < Place(Find<Button>(content, "Open logs folder"), content).Top || t.Top > Place(Find<Button>(content, "Open logs folder"), content).Bottom || t.Right < Place(Find<Button>(content, "Open logs folder"), content).Left)), $"700 wide the tabs stand at {string.Join(", ", narrow)}");
                Whole("the tabs, narrow", content, size);
            });
        });

        await on.Story("each of the ten pages is reached by its place and its tab, and holds every control that the places before had", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                // As the ten places had them on 26 December 2026, before they became four. Speech is not set up here, so every page has the button for it once.
                const string Speech = "Set up speech (482 MB)";
                var had = new Dictionary<string, string[]>
                {
                    ["Status"] = [Speech, "Push to Talk", "Open Mic", "Mute", "Try again"],
                    ["Mind"] = [Speech, "Claude", "With an API key", "On this PC", "My Claude plan", "My API key", "API key", "Forget the key", "Use this key", "Check again", "How to install Claude Code", "Let it see the screen"],
                    ["Mega"] = [Speech, "Mega's voice", "The longest talk", "Start", "Stop", "Read what they said", "Open their folder"],
                    ["Rules"] = [Speech, "Add rule", "New rule"],
                    ["Names"] = [Speech, "Add name", "New name", "Edit: مايز", "Delete: مايز", "Edit: Khaled", "Delete: Khaled", "Edit: Maiz", "Delete: Maiz"],
                    ["Facts"] = [Speech, "Add fact", "New fact"],
                    ["History"] = [Speech, "Clear", "Delete all requests", "Keep"],
                    // Hearing, then Voice.
                    ["Audio"] = ["Microphone", "Open privacy settings", "Only my voice", "Learn my voice", "Change the speech engine", Speech, "Try again", "Cancel", "Parakeet", "Whisper", "Cohere", "English", "Arabic", "Either (it decides)", "Whisper: fast (base.en)", "Whisper: more accurate (small.en)",
                        "Spoken replies", "Voice", "Calm", "Witty", "Butler", "Unhinged", "New notifications", "Greeting at start"],
                    ["Keys"] = [Speech, "Talk key", "Dictation key", "Type a request"],
                    ["Recordings"] = [Speech, "Test session", "From", "To", "Play", "Export ZIP", "Delete", "Delete for good", "Keep", "Open recordings folder", "A recording ends by itself", "Recordings are kept", "Mark missed command", "Open the log folder"],
                };
                var frame = new[] { "Open logs folder", "Undo" };
                foreach (var (place, page) in Leaves)
                {
                    var content = (FrameworkElement)Window(owner, page).Content;
                    Expect(At(content).Split(", ")[0] == place && (place == page || Find<RadioButton>(content, page) is { IsChecked: true } tab && Seen(tab)), page + " is not chosen in " + place);
                    var holds = All<Control>(content).Where(c => c.TemplatedParent is null && (c is ButtonBase or ComboBox or TextBox or PasswordBox) && !(c is RadioButton r && Tab(r))).Select(AutomationName).Where(n => !frame.Contains(n));
                    Same(had[page].Order(StringComparer.Ordinal), holds.Order(StringComparer.Ordinal), "the controls of " + page);
                }
                // Audio has two groups, each under its name: on the left what it hears with, on the right how it speaks.
                var audio = (FrameworkElement)Window(owner, "Audio").Content;
                Rect Top(string words) => All<FrameworkElement>(audio).Where(e => Seen(e) && string.Equals(e is Caps c ? c.Text : (e as TextBlock)?.Text, words, StringComparison.OrdinalIgnoreCase) && (e is not Caps || System.Windows.Automation.AutomationProperties.GetHeadingLevel(e) != System.Windows.Automation.AutomationHeadingLevel.None)).Select(e => Place(e, audio)).DefaultIfEmpty(new Rect(double.NaN, double.NaN, 0, 0)).Single();
                var groups = new[] { new[] { "Listening", "Microphone", "Only my voice", "Speech engine" }, new[] { "Speaking", "Spoken replies", "Voice", "Humour", "New notifications", "Greeting at start" } }.Select(g => g.Select(Top).ToList()).ToList();
                foreach (var down in groups) Expect(down.Zip(down.Skip(1)).All(p => p.First.Top < p.Second.Top), "Audio, from the top: " + string.Join(", ", down));
                Expect(groups[0].Max(r => r.Right) < groups[1].Min(r => r.Left) && groups[0][0].Top == groups[1][0].Top, "Audio: listening and speaking do not stand beside one another");
                // The line about the AI in use shows when it is not ready, and only then.
                typeof(Engine).GetProperty(nameof(Engine.ClaudeReady))!.SetValue(owner.Rig.Engine, false);
                var ai = Window(owner, "Mind");
                ai.Refresh(); Again(ai.Content);
                Expect(Texts(ai.Content).Any(t => Seen(t) && t.Text == "The AI in use") && All<Button>(ai.Content).Any(b => Seen(b) && AutomationName(b) == "Check again"), "the AI is not ready, and its page has no line for it");
                // What a key such as Caps Lock costs is said only while one is the talk key.
                var keys = Window(owner, "Keys");
                bool Costs() => Texts(keys.Content).Any(t => Seen(t) && t.Text.Contains("usual job", StringComparison.Ordinal));
                Expect(owner.Settings.Hotkey == Desktop.DefaultTalkKey && !Costs(), "right Ctrl keeps its usual job, and the page says otherwise");
                Pick(keys.Content, "Talk key", "Caps Lock");
                keys.Refresh(); Again(keys.Content);
                Expect(owner.Settings.Hotkey == "capslock" && Costs(), "Caps Lock is the talk key, and nothing says what that costs");
            });
        });

        await on.Story("what is wrong is a notice on every page but Status and the page that mends it, which say it themselves, and its button goes to that page: Settings, Audio for speech, Mind for the AI", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                SpeechSetup.Preferred = SpeechEngine.Parakeet;
                // The plate above the page: a dot, the fault and the button that mends it.
                static List<Cut> Notices(object content, string wrong) => All<Cut>(content).Where(c => Seen(c) && c.TemplatedParent is null && c.Child is DockPanel line && line.Children.OfType<TextBlock>().Any(t => t.Text == wrong)).ToList();
                foreach (var page in Pages)
                {
                    var w = Window(owner, page);
                    w.Refresh(); Again(w.Content);
                    var notices = Notices(w.Content, "Speech is not set up");
                    Expect(notices.Count == (page is "Status" or "Audio" ? 0 : 1) && notices.All(n => All<Button>(n).Count(b => AutomationName(b) == "Set up speech (482 MB)") == 1), $"{page} has {notices.Count} notices about speech");
                }
                var audio = Window(owner, "Audio").Content;
                Expect(Texts(All<SpeechSetupPanel>(audio).Single()).Any(t => Seen(t) && t.Text == "Speech is not set up. The talk key works once it is." && t.Foreground == Look.Warn), "the line of the speech engine does not say it, in the colour of a fault");

                // The model is on the disk and does not load: "Try again" fetches nothing, and nothing here may try to load a made-up model.
                owner.Speech.Dispose();
                Expect(SpeechSetup.ModelsFolder.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase), "these are the owner's own models: " + SpeechSetup.ModelsFolder);
                var put = SpeechModels.Parts(SpeechEngine.Parakeet, "").SelectMany(m => m.Files.Select(f => (File: SpeechSetup.PathOf(m, f), Text: "x")).Append((File: SpeechSetup.PathOf(m, SpeechModels.Marker), Text: m.Sha256))).ToList();
                foreach (var (file, text) in put) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, text); }
                try
                {
                    Expect(SpeechSetup.Installed(SpeechEngine.Parakeet), "the made-up model does not count, so the button would fetch a real one");
                    foreach (var from in new[] { "Status", "Rules", "History", "Keys" })
                    {
                        SpeechSetup.MarkBroken(SpeechEngine.Parakeet, "The speech model could not load.");
                        var w = Window(owner, from);
                        w.Refresh(); Again(w.Content);
                        Expect(Notices(w.Content, "Speech does not work").Count == (from == "Status" ? 0 : 1), from + " has no notice that speech does not work");
                        Click(w.Content, "Try again");
                        Expect(At(w.Content) == "Settings, Audio" && All<RadioButton>(w.Content).Any(r => Seen(r) && r.IsChecked == true && AutomationName(r) == "Audio") && All<SpeechSetupPanel>(w.Content).Any(p => Seen(p)), $"from {from} the button does not go to Settings, Audio");
                        Expect(((Task?)typeof(SpeechSetup).GetField("running", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null))?.Wait(10_000) != false && SpeechSetup.Status.Ready, "the button does not try speech again");
                    }
                }
                finally { foreach (var (file, _) in put) File.Delete(file); SpeechSetup.Retry(SpeechEngine.Parakeet); }

                // The AI: Mind mends it and has a line for it. The AIs of this story are made up, so "Check again" asks nobody.
                void SignedOut() { typeof(Engine).GetProperty(nameof(Engine.Claude))!.SetValue(owner.Rig.Engine, Engine.SignInText); typeof(Engine).GetProperty(nameof(Engine.ClaudeReady))!.SetValue(owner.Rig.Engine, false); }
                foreach (var page in Pages)
                {
                    SignedOut();
                    var w = Window(owner, page);
                    w.Refresh(); Again(w.Content);
                    var notices = Notices(w.Content, "Claude is not ready");
                    Expect(notices.Count == (page is "Status" or "Mind" ? 0 : 1), $"{page} has {notices.Count} notices about the AI");
                    if (page is not ("Status" or "Names" or "Keys")) continue;
                    Click(w.Content, "Check again");
                    Expect(At(w.Content) == "Mind" && Texts(w.Content).Any(t => Seen(t) && t.Text == "The AI in use"), $"from {page} the button does not go to Mind");
                }
            });
        });

        await on.Story("on a usual day every one of the nine pages fits its room without scrolling, and no list scrolls inside a page", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                Fill(owner.Settings);
                Worked(owner);
                foreach (var words in new[] { "open Discord", "what is the weather", "open Notepad" }) Remember(owner.Rig.Engine, words, "Discord");
                var (wrong, wants) = (new List<string>(), new List<string>());
                foreach (var page in Pages)
                {
                    var content = (FrameworkElement)Ready(owner, page).Content;
                    Expect(At(content).Split(", ")[^1] == page, page + " is not the page that is measured");
                    var size = Lay(content, Wide);
                    wants.Add($"{page} wants {size.Height} of {High}");
                    if (size.Height > High) wrong.Add($"{page} wants {size.Height} of {High}");
                    if (All<ScrollViewer>(content).Any(s => s.TemplatedParent is null && Inside<ScrollViewer>(System.Windows.Media.VisualTreeHelper.GetParent(s)))) wrong.Add(page + " has a list that scrolls inside the page");
                }
                File.WriteAllLines(Path.Combine(pictures, "fit.txt"), wants);
                Expect(wrong.Count == 0, string.Join("; ", wrong));
            });
        });

        await on.Story("Mega shows what they did last and opens its files, and never has the voice of Onyx", async () =>
        {
            using var owner = await Owner.Start("dark");
            var tools = HumanVoice.Tools;
            HumanVoice.Tools = Path.Combine(Settings.Folder, "tools");
            foreach (var file in new[] { "audio-cpp/audiocpp_server.exe", "models/qwen-tts/qwen3-tts-12hz-1.7b-base-q8_0_v2.gguf" }.Concat(HumanVoice.Voices.Select(v => $"voices/{v.Id}.wav")))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(HumanVoice.Tools, file))!);
                File.WriteAllText(Path.Combine(HumanVoice.Tools, file), "");
            }
            try { await owner.Do(() =>
            {
                Look.Motion = () => false;
                var s = owner.Settings;
                var w = Window(owner, "Mega");
                string Says() { w.Refresh(); Again(w.Content); return string.Join(" | ", Texts(w.Content).Where(t => Seen(t)).Select(t => t.Text)); }
                Expect(Says().Contains("Nothing yet.", StringComparison.Ordinal), "with no task it says " + Says());
                Worked(owner);
                Expect(Says() is var now && now.Contains("Compare three phones", StringComparison.Ordinal) && now.Contains("The middle one is the best buy.", StringComparison.Ordinal) && now.Contains("You stopped them.", StringComparison.Ordinal) && !now.Contains("Nothing yet.", StringComparison.Ordinal), "their tasks: " + Says());
                var shown = new List<string>();
                owner.Rig.Engine.ShowFile = shown.Add;
                Click(w.Content, "Open: Phones.md");
                Expect(shown.Count == 0 && Texts(w.Content).Any(t => t.Text == "Phones.md cannot be opened"), "a file that is gone is opened, or nobody says so");
                Directory.CreateDirectory(Settings.Shared);
                File.WriteAllText(Path.Combine(Settings.Shared, "Phones.md"), "x");
                Click(w.Content, "Open: Phones.md");
                Same(new[] { Path.Combine(Settings.Shared, "Phones.md") }, shown, "opened");

                string[] Offered(string list) => Find<ComboBox>(w.Content, list).Items.Cast<ComboBoxItem>().Select(i => (string)i.Tag).ToArray();
                string? Chosen(string list) => (Find<ComboBox>(w.Content, list).SelectedItem as ComboBoxItem)?.Tag as string;
                Expect(Offered("Mega's voice").Length > 0 && !Offered("Mega's voice").Contains(s.Voice) && Chosen("Mega's voice") == "calm-man", "voices for Mega: " + string.Join(", ", Offered("Mega's voice")));
                // Onyx takes the voice of Mega: Mega gets the one that Onyx had, and Voice says so.
                var before = s.Voice;
                To(w.Content, "Audio");
                Find<ComboBox>(w.Content, "Voice").SelectedItem = Find<ComboBox>(w.Content, "Voice").Items.Cast<ComboBoxItem>().Single(i => (string)i.Tag == "calm-man");
                Expect(Settings.Load() is var kept && kept.Voice == "calm-man" && kept.MegaVoice == before, $"Onyx has {kept.Voice}, Mega {kept.MegaVoice}");
                w.Refresh(); Again(w.Content);
                var voices = Find<ComboBox>(w.Content, "Voice").Items.Cast<ComboBoxItem>().Select(i => (string)i.Content).ToList();
                Expect(voices.Count(v => v.EndsWith(" · Mega", StringComparison.Ordinal)) == 1 && voices.Contains(HumanVoice.Voices.Single(v => v.Id == before).Name + " · Mega"), "nobody says that Mega has another voice: " + string.Join(", ", voices));
                To(w.Content, "Mega");
                Expect(Chosen("Mega's voice") == before && !Offered("Mega's voice").Contains("calm-man"), "two with one voice");
                var other = Offered("Mega's voice").First(v => v != before);
                Find<ComboBox>(w.Content, "Mega's voice").SelectedItem = Find<ComboBox>(w.Content, "Mega's voice").Items.Cast<ComboBoxItem>().Single(i => (string)i.Tag == other);
                Expect(Settings.Load().MegaVoice == other && All<Saved>(w.Content).Single().Visibility == Visibility.Visible, "their voice was not saved, or without the circle");
            }); }
            finally { HumanVoice.Tools = tools; }
        });

        await on.Story("an empty list says so, and no longer once something stands in it", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                owner.Settings.Known.Set([]);
                foreach (var (page, kind) in new[] { ("Rules", "rule"), ("Names", "name"), ("Facts", "fact") })
                {
                    var w = Window(owner, page);
                    bool Empty() { w.Refresh(); Again(w.Content); return Texts(w.Content).Any(t => Seen(t) && t.Text == $"No {kind}s yet."); }
                    Expect(Empty(), page + " is empty and does not say so");
                    Set(w.Content, "New " + kind, "Something short"); Click(w.Content, "Add " + kind);
                    Expect(!Empty() && Texts(w.Content).Any(t => Seen(t) && t.Text == "Something short"), page + " still says that it is empty");
                }
            });
        });
    }

    /// <summary>Tasks of Mega as they are kept: one with files, one that was stopped, one that broke off.</summary>
    private static void Worked(Owner owner)
    {
        var e = owner.Rig.Engine;
        if (e.MegaTasks.Count > 0) return;
        var all = (List<MegaTask>)e.MegaTasks;
        all.Add(new(DateTime.Now.AddDays(-1), ["Find a quiet hotel near the harbour for two nights"], null, [], "stopped"));
        all.Add(new(DateTime.Now.AddHours(-3), ["Write a plan for learning Turkish in three months"], "SAY: The plan has twelve weeks, with one hour a day.", ["Turkish plan.md"], "done"));
        all.Add(new(DateTime.Now.AddHours(-1), ["Compare three phones under 200 dinars and tell me which one to buy"], "SAY: The middle one is the best buy.", ["Phones.md", "Phones, all prices.csv"], "done"));
    }
}
