using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>What the owner can do to their rules, names and facts. Every name and fact here is made up.</summary>
internal sealed partial class UiChecks
{
    private static readonly string[] MadeUp = { "Always answer in English", "Never call anyone by a nickname in a message", "ابدأ كل رسالة بالسلام" };

    private static void Fill(Settings s)
    {
        foreach (var rule in MadeUp) s.AddRule(rule);
        s.AddRule("Keep every answer under two sentences unless I ask for more, and leave out greetings, thanks and anything that I already know from the question itself");
        s.Turn(MadeUp[1], false);
        s.Known.Change("Khaled", new KnownName("Khaled") { Called = ["Habibi", "the boss"], Misheard = ["Kalid", "call it"] });
        s.Known.Change("Maiz", new KnownName("Maiz") { Misheard = ["maze"] });
        foreach (var fact in new[] { "My car is parked at B2", "The spare key is with Torvenko", "الاجتماع كل يوم أحد الساعة التاسعة" }) s.AddFact(fact);
    }

    /// <summary>The pages of the owner with something on them, in the states that a click brings.</summary>
    private static IEnumerable<(string Name, FrameworkElement Content)> Yours(Owner owner)
    {
        var s = owner.Settings;
        if (s.Facts.Count == 0) Fill(s);
        Worked(owner);
        // On a usual day, with something on each.
        foreach (var page in Pages.Where(p => p != "History")) yield return (page + "-full", (FrameworkElement)Ready(owner, page).Content);
        var name = Ready(owner, "Names");
        Click(name.Content, "Edit: Khaled");
        yield return ("Names-edit", (FrameworkElement)name.Content);
        var rule = Ready(owner, "Rules");
        Click(rule.Content, "Edit: " + MadeUp[0]);
        Set(rule.Content, "Rule", MadeUp[2]); Click(rule.Content, "Done");
        yield return ("Rules-edit-refused", (FrameworkElement)rule.Content);
        var gone = Ready(owner, "Facts");
        Click(gone.Content, "Delete: My car is parked at B2");
        yield return ("Facts-undo", (FrameworkElement)gone.Content);
        Click(gone.Content, "Undo");
    }

    private static async Task You(Headless on, string pictures)
    {
        static bool Shows(HudPages w, string words) { w.Refresh(); Again(w.Content); return Texts(w.Content).Any(t => Seen(t) && t.Text == words); }
        static bool Offers(HudPages w) { w.Refresh(); Again(w.Content); return All<Button>(w.Content).Any(b => Seen(b) && AutomationName(b) == "Undo"); }

        await on.Story("a rule is added, changed, switched off and on, deleted and brought back, and each is on the disk at once", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                var w = Window(owner, "Rules");
                void Disk(string what, string[] rules, params string[] off) { var s = Settings.Load(); Same(rules, s.Rules, what); Same(off, s.RulesOff, what + ", off"); }
                void Add(string words) { Set(w.Content, "New rule", words); Click(w.Content, "Add rule"); }
                Add("Answer in English"); Add("  No names  "); Add("Be brief");
                Disk("added", ["Answer in English", "No names", "Be brief"]);
                Expect(Shows(w, "No names") && Find<TextBox>(w.Content, "New rule").Text == "", "the new rule does not show, or its words stay in the box");
                Add("no names");
                Expect(Shows(w, "This rule is there already.") && owner.Settings.Rules.Count == 3, "the same rule twice");
                Add("   ");
                Disk("nothing written", ["Answer in English", "No names", "Be brief"]);

                Click(w.Content, "Edit: No names");
                Same("No names", Find<TextBox>(w.Content, "Rule").Text, "what stands in the box");
                Set(w.Content, "Rule", "Be brief"); Click(w.Content, "Done");
                Expect(Shows(w, "Another rule says this already.") && All<TextBox>(w.Content).Any(b => AutomationName(b) == "Rule"), "two rules with the same words");
                double Top(FrameworkElement of) => of.TransformToAncestor((FrameworkElement)w.Content).Transform(new Point()).Y;
                Expect(Top(Texts(w.Content).First(t => Seen(t) && t.Text == "Another rule says this already.")) is var why && why > Top(Find<TextBox>(w.Content, "Rule")) && why < Top(Find<Button>(w.Content, "Done")), "the reason does not stand at the box that it is about");
                Set(w.Content, "Rule", ""); Click(w.Content, "Done");
                Disk("an empty rule", ["Answer in English", "No names", "Be brief"]);
                Set(w.Content, "Rule", "No names in messages"); Click(w.Content, "Done");
                Disk("changed", ["Answer in English", "No names in messages", "Be brief"]);
                Expect(Shows(w, "No names in messages") && !Shows(w, "No names") && !Offers(w) && !All<TextBox>(w.Content).Any(b => AutomationName(b) == "Rule"), "the change does not show, or counts as a delete");
                Click(w.Content, "Edit: Be brief"); Set(w.Content, "Rule", "Be long"); Click(w.Content, "Cancel");
                Disk("cancelled", ["Answer in English", "No names in messages", "Be brief"]);

                // The engine and the AI read Rules, so one that is off must not be there.
                void Press(string rule) { var c = Find<CheckBox>(w.Content, rule); c.IsChecked = c.IsChecked != true; c.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); w.Refresh(); Again(w.Content); }
                Press("No names in messages");
                Disk("off", ["Answer in English", "Be brief"], "No names in messages");
                Expect(Find<CheckBox>(w.Content, "No names in messages").IsChecked == false && !Offers(w), "it does not show that it is off, or counts as a delete");
                Press("No names in messages");
                Disk("on again", ["Answer in English", "Be brief", "No names in messages"]);
                Press("Be brief");
                Click(w.Content, "Edit: Be brief"); Set(w.Content, "Rule", "Be very brief"); Click(w.Content, "Done");
                Disk("changed while it is off", ["Answer in English", "No names in messages"], "Be very brief");

                Click(w.Content, "Delete: Answer in English");
                Disk("deleted", ["No names in messages"], "Be very brief");
                Expect(!Shows(w, "Answer in English") && Offers(w) && Shows(w, "Deleted the rule “Answer in English”"), "no word about what was deleted");
                Click(w.Content, "Undo");
                Disk("brought back to its place", ["Answer in English", "No names in messages"], "Be very brief");
                Expect(Shows(w, "Answer in English") && !Offers(w), "it does not show again, or can be undone twice");
                Click(w.Content, "Delete: Be very brief"); Click(w.Content, "Undo");
                Disk("one that was off comes back off", ["Answer in English", "No names in messages"], "Be very brief");
            });
        });

        await on.Story("a name is added, gets its nicknames and what was heard instead, is deleted and brought back whole", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                var w = Window(owner, "Names");
                KnownName? Kept(string name) => Settings.Load().Known.All.FirstOrDefault(n => n.Name == name);
                Set(w.Content, "New name", "Torvenko"); Click(w.Content, "Add name");
                Expect(Kept("Torvenko") is { Called.Count: 0, Misheard.Count: 0 }, "not added");
                Click(w.Content, "Edit: Torvenko");
                Set(w.Content, "Also called", "Tor، the tall one,, "); Set(w.Content, "Misheard as", "door bench co"); Set(w.Content, "Name", "Torwenko");
                Click(w.Content, "Done");
                void Whole(string what) => Expect(Kept("Torwenko") is { Called: ["Tor", "the tall one"], Misheard: ["door bench co"] }, what);
                Whole("not changed");
                Expect(Kept("Torvenko") is null && Shows(w, "Also called Tor, the tall one") && Shows(w, "Misheard as door bench co") && !Offers(w), "the window does not say so");
                Click(w.Content, "Edit: Torwenko"); Set(w.Content, "Name", "Khaled"); Click(w.Content, "Done");
                Expect(Shows(w, "Another entry has this name already."), "two entries with one name"); Whole("lost over a refusal");
                Click(w.Content, "Cancel");
                Click(w.Content, "Delete: Torwenko");
                Expect(Kept("Torwenko") is null && Offers(w), "not deleted");
                // They write to them again meanwhile, and the bare name comes by itself.
                owner.Settings.Known.Add("Torwenko");
                Click(w.Content, "Undo"); Whole("not brought back whole");
                Expect(Settings.Load().Known.All.Count == 4, "one of the names is there twice");
            });
        });

        await on.Story("a fact is added, changed, deleted and brought back, and leaving the pages keeps what stands in an open box", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                var w = Window(owner, "Facts");
                foreach (var fact in new[] { "My car is parked at B2", "The spare key is with Torvenko" }) { Set(w.Content, "New fact", fact); Click(w.Content, "Add fact"); }
                foreach (var no in new[] { "My password is Tulip-4471", "The patient in room two is allergic" }) { Set(w.Content, "New fact", no); Click(w.Content, "Add fact"); }
                Same(new[] { "My car is parked at B2", "The spare key is with Torvenko" }, Settings.Load().Facts, "a password or a patient was kept");
                Set(w.Content, "New fact", "");
                Click(w.Content, "Edit: My car is parked at B2"); Set(w.Content, "Fact", "My car is parked at B3"); Click(w.Content, "Done");
                Same(new[] { "My car is parked at B3", "The spare key is with Torvenko" }, Settings.Load().Facts, "changed");
                Click(w.Content, "Delete: My car is parked at B3");
                Same(new[] { "The spare key is with Torvenko" }, Settings.Load().Facts, "deleted");
                Click(w.Content, "Undo");
                Same(new[] { "My car is parked at B3", "The spare key is with Torvenko" }, Settings.Load().Facts, "brought back");
                Click(w.Content, "Edit: My car is parked at B3"); Set(w.Content, "Fact", "My car is parked at C1");
                w.Leave();
                Same(new[] { "My car is parked at C1", "The spare key is with Torvenko" }, Settings.Load().Facts, "after leaving");
            });
        });

        await on.Story("what could not be saved has no circle, every page says so, and “Try again” saves it", async () =>
        {
            using var owner = await Owner.Start("dark", openMic: false);
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                var w = Window(owner, "Facts");
                owner.Settings.Save();
                var circle = All<Saved>(w.Content).Single();
                const string Says = "Your changes are not saved";
                bool Told() => Texts(w.Content).Any(t => t.Text == Says && Seen(t));
                using (new FileStream(Path.Combine(Settings.Folder, "settings.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Set(w.Content, "New fact", "My car is parked at B2"); Click(w.Content, "Add fact");
                    Expect(owner.Settings.Trouble is not null && circle.Visibility != Visibility.Visible, "it says “Saved”");
                    Again(w.Content);
                    Expect(Told(), "the page does not say it");
                    To(w.Content, "Status"); w.Refresh(); Again(w.Content);
                    Expect(Told() && Texts(w.Content).Any(t => t.Text.StartsWith(owner.Settings.Trouble!, StringComparison.Ordinal)), "Status does not say why");
                    To(w.Content, "Facts"); Again(w.Content);
                }
                Click(w.Content, "Try again"); Again(w.Content);
                Expect(!Told() && All<Saved>(w.Content).Single().Visibility == Visibility.Visible, "it is saved, and the page does not say so");
                Same(new[] { "My car is parked at B2" }, Settings.Load().Facts, "facts");
            });
        });

        await on.Story("what a voice deletes can be undone in the window, what the window deletes comes back with “put it back”, and not when something else was asked since", async () =>
        {
            using var owner = await Owner.Start("dark");
            var (rig, s) = (owner.Rig, owner.Settings);
            HudPages w = null!;
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                s.AddRule("Answer in English"); s.AddRule("Be brief");
                w = Window(owner, "Rules");
                // As the engine drops one that the owner said has to go.
                s.DropRule("Be brief");
                Expect(Offers(w), "the window does not offer it"); Click(w.Content, "Undo");
                Same(new[] { "Answer in English", "Be brief" }, s.Rules, "undone in the window");
                Click(w.Content, "Delete: Be brief");
            });
            await rig.Say("put it back");
            await owner.Do(() =>
            {
                Same(new[] { "Answer in English", "Be brief" }, Settings.Load().Rules, "undone by voice");
                Expect(!Offers(w) && rig.Engine.History[^1].Done is var done && rig.Engine.Status.Contains("Back again", StringComparison.Ordinal), $"it says “{rig.Engine.Status}”");
                Click(w.Content, "Delete: Be brief");
            });
            await rig.Say("open Notepad"); await rig.Say("undo that");
            await owner.Do(() => Same(new[] { "Answer in English" }, s.Rules, "“undo that” after another request is not about the rule"));
        });

        await on.Story("deleted requests come back with Undo, all of them too, and are gone for good when the owner leaves the pages", async () =>
        {
            using var owner = await Owner.Start("dark");
            foreach (var words in new[] { "which Ali", "open Notepad", "this breaks" }) await owner.Rig.Say(words);
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                var e = owner.Rig.Engine;
                var before = e.History.Select(h => h.Done.Said).ToList();
                var w = Window(owner, "History");
                Click(w.Content, "Delete: open Notepad");
                Expect(e.History.Count == 2 && Offers(w), "not deleted, or not offered");
                Click(w.Content, "Undo");
                Same(before, e.History.Select(h => h.Done.Said), "one brought back to its place");
                Click(w.Content, "Clear"); Click(w.Content, "Delete all requests");
                Expect(e.History.Count == 0 && Shows(w, "Deleted all you asked"), "not cleared");
                Click(w.Content, "Undo");
                Same(before, e.History.Select(h => h.Done.Said), "all brought back");
                Click(w.Content, "Delete: open Notepad");
                w.Leave();
                Expect(owner.Settings.Gone is null, "nobody looks at the pages any more, and what was deleted is still held");
            });
        });

        await on.Story("with the most rules, names and facts each page opens fast, and a rule too many says so", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                var s = owner.Settings;
                s.Known.Set(Enumerable.Range(0, Known.Most).Select(i => new KnownName($"Name{i}") { Called = [$"Nick{i}"] }));
                s.Facts = Enumerable.Range(0, 200).Select(i => $"Fact number {i}").ToList();
                s.Rules = Enumerable.Range(0, Standing.Most).Select(i => $"Rule number {i}").ToList();
                s.Save();
                s.RulesOff = ["One that is off"];
                var clock = System.Diagnostics.Stopwatch.StartNew();
                HudPages w = null!;
                foreach (var page in new[] { "Facts", "Names", "Rules" })
                {
                    clock.Restart();
                    w = Window(owner, page);
                    File.AppendAllText(Path.Combine(pictures, "most.txt"), $"{page} opens in {clock.ElapsedMilliseconds} ms with 200 names, 200 facts and 31 rules\n");
                    Expect(clock.ElapsedMilliseconds < 1500, $"{page} takes {clock.ElapsedMilliseconds} ms to open");
                }
                Set(w.Content, "New rule", "One more"); Click(w.Content, "Add rule");
                Expect(Texts(w.Content).Any(t => Seen(t) && t.Text.StartsWith("30 rules are on already.", StringComparison.Ordinal)) && s.Rules.Count == 30 && !s.Rules.Contains("One more"), "one too many is lost without a word");
                Expect(!s.Turn("One that is off", true) && s.RulesOff.Count == 1, "one too many goes on");
                // Undo has no room, and must not push another one out.
                s.DropRule("Rule number 3"); s.AddRule("In its place");
                Expect(!s.Undo() && s.Rules.Contains("In its place") && s.Rules.Contains("Rule number 29"), "Undo pushed a rule out");
                // One that rests, is said again and is then deleted.
                s.Turn("Rule number 5", false); s.AddRule("Rule number 5"); s.Gone = null; s.DropRule("Rule number 5");
                Expect(!s.Rules.Concat(s.RulesOff).Contains("Rule number 5") && s.Gone is not null, "a rule that was off once comes back when it is deleted");
            });
        });
    }

    /// <summary>All of it with the keyboard alone, in a real window.</summary>
    private static void Hands(HudPages w, Settings settings, Action<Key> press, Action settle)
    {
        static string At() => Keyboard.FocusedElement is UIElement at ? AutomationName(at) : "nothing";
        w.Go("Memory"); settle();
        Find<RadioButton>(w, "Rules").IsChecked = true; settle();
        var box = Find<TextBox>(w, "New rule");
        box.Focus(); box.Text = "Be brief"; press(Key.Enter);
        Expect(settings.Rules is ["Be brief"] && At() == "New rule", $"Enter does not add a rule, or the keyboard is at {At()}");
        Find<Button>(w, "Edit: Be brief").Focus(); press(Key.Enter); settle();
        Expect(At() == "Rule", $"Edit leaves the keyboard at {At()}");
        ((TextBox)Keyboard.FocusedElement).Text = "Be long"; press(Key.Escape); settle();
        Expect(settings.Rules is ["Be brief"], "Escape keeps the change");
        Find<Button>(w, "Edit: Be brief").Focus(); press(Key.Enter); settle();
        ((TextBox)Keyboard.FocusedElement).Text = "Be very brief"; press(Key.Enter); settle();
        Expect(settings.Rules is ["Be very brief"], "Enter does not keep the change");
        Find<Button>(w, "Edit: Be very brief").Focus(); press(Key.Enter); settle();
        ((TextBox)Keyboard.FocusedElement).Text = "Be kind"; box.Focus(); settle();
        Expect(settings.Rules is ["Be kind"], "going elsewhere loses the change");
        Find<Button>(w, "Delete: Be kind").Focus(); press(Key.Enter); settle();
        Expect(settings.Rules.Count == 0 && At() == "Undo", $"after a delete the keyboard is at {At()}");
        press(Key.Enter); settle();
        // The button is gone, and the keyboard is on the tab of the page.
        Expect(settings.Rules is ["Be kind"] && At() == "Rules" && Keyboard.FocusedElement is RadioButton { GroupName: "onyx-tab-Memory", IsChecked: true }, $"Undo does nothing for the keyboard, or leaves it at {At()}");
        // A voice deletes something else while the owner writes.
        settings.AddRule("Be late"); w.Refresh(); settle();
        Find<Button>(w, "Edit: Be kind").Focus(); press(Key.Enter); settle();
        ((TextBox)Keyboard.FocusedElement).Text = "Be ki";
        settings.DropRule("Be late"); w.Refresh(); settle();
        Expect(At() == "Rule" && Keyboard.FocusedElement is TextBox { Text: "Be ki" } && settings.Rules is ["Be kind"], $"a delete by voice takes the keyboard away while the owner writes, to {At()}");
        press(Key.Escape); settle();
    }
}
