using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Onyx.Core;

namespace Onyx.App;

/// <summary>What Onyx keeps about its owner: their rules, the names they use, and facts. Each list has a place of its own, and is added to, changed and cut in the same way.</summary>
internal sealed partial class HudPages
{
    private Shelf rules = null!, names = null!, facts = null!;
    private Border offer = null!;
    private TextBlock offered = null!;
    private Button undo = null!;
    /// <summary>Older deletes than this were made before the console opened these pages, and nobody there remembers them.</summary>
    private long opened = Environment.TickCount64 - Fresh;
    private const long Fresh = 120_000;
    private Settings.Taken? shown;

    private Shelf Kind(string name, int longest, string hint, Func<string, string?> add) => new(name, longest, hint, add, Keep, Refresh);

    private StackPanel RulesPage()
    {
        rules = Kind("rule", Standing.Longest, "Always answer in English", text =>
            settings.Rules.Concat(settings.RulesOff).Contains(text, StringComparer.OrdinalIgnoreCase) ? "This rule is there already."
            : Settings.Unfit(text) ?? (settings.AddRule(text) ? null : $"{Standing.Most} rules are on already. Turn one off or delete one first."));
        var page = Shelved(rules, "New rule", "They hold for every request. Write one here, or say “from now on …” or “always …”.", "Your rules");
        // Deleting the rule leaves the copies that older versions made of the settings.
        if (Settings.CopiesWithSecrets() is { Count: > 0 } copies)
        {
            var says = Note($"{(copies.Count == 1 ? "An older copy" : $"{copies.Count} older copies")} of the settings on this PC also {(copies.Count == 1 ? "holds" : "hold")} a password: {string.Join(", ", copies.Select(Path.GetFileName))}. Onyx does not use {(copies.Count == 1 ? "it" : "them")} any more. Deleted copies do not come back.");
            var box = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
            var delete = Press(copies.Count == 1 ? "Delete that copy" : "Delete those copies", () =>
            {
                var left = 0;
                foreach (var copy in copies) try { File.Delete(copy); } catch (Exception e) { left++; Native.Log("settings copy", e); }
                if (left == 0) box.Visibility = Visibility.Collapsed; else says.Text = $"{left} of them could not be deleted.";
            });
            delete.Margin = new Thickness(0, 8, 0, 0);
            box.Children.Add(says); box.Children.Add(delete);
            page.Children.Insert(0, box);
        }
        return page;
    }

    private StackPanel NamesPage()
    {
        names = Kind("name", Known.Longest, "A person, or a word that speech gets wrong", text =>
            settings.Known.Add(text) ? null : settings.Known.All.Count < Known.Most ? "This name is there already." : $"{Known.Most} names are kept already. Delete one first.");
        return Shelved(names, "New name", "People and words, spelled your way. People you send messages to are added for you.", "Names it knows");
    }

    private StackPanel FactsPage()
    {
        facts = Kind("fact", Lasting.Longest, "My car is parked at B2", text =>
        {
            if (Lasting.Refused(text) is { } no) return no;
            if (settings.Facts.Contains(text, StringComparer.OrdinalIgnoreCase)) return "This fact is there already.";
            if (settings.Facts.Count >= Lasting.Most) return $"{Lasting.Most} facts are kept already. Delete one first.";
            settings.AddFact(text);
            return null;
        });
        return Shelved(facts, "New fact", "What Onyx should know about you. Write one here, or say “remember that …”.", "What it knows");
    }

    /// <summary>On the left a new one is written, on the right stand all of them.</summary>
    private static StackPanel Shelved(Shelf shelf, string add, string about, string all) => Page(new Side(0.4, Part(add, Note(about), shelf.New), Part(all, shelf)));

    private void RefreshLists()
    {
        // The newest first, right under the box it was written in. What is off stands below.
        rules.Show(settings.Rules.AsEnumerable().Reverse().Select(r => (r, On: true)).Concat(settings.RulesOff.Select(r => (r, On: false))).Select(r => new Shelf.Item(r.r, r.On + r.r,
            () => RuleSwitch(r.r, r.On), Delete: () => settings.DropRule(r.r), Fields: new[] { ("Rule", Outgoing.Clean(r.r), "") },
            Change: to => Settings.Unfit(to[0]) ?? (settings.Reword(r.r, to[0]) ? null : "Another rule says this already."))).ToList());
        names.Show(settings.Known.All.Reverse().Select(n => new Shelf.Item(n.Name, string.Join('\n', n.Called.Prepend(n.Name)) + "\r" + string.Join('\n', n.Misheard),
            () => NameWords(n), Delete: () => settings.Known.Remove(n.Name),
            Fields: new[] { ("Name", n.Name, ""), ("Also called", string.Join(", ", n.Called), "Nicknames, with commas between them"), ("Misheard as", string.Join(", ", n.Misheard), "What was written instead, with commas between them") },
            Change: to =>
            {
                static string[] Each(string words) => words.Split(new[] { ',', '،', ';', '؛' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                // Change also says no when nothing changed, so this is asked first.
                if (settings.Known.Names.Any(o => o != n.Name && string.Equals(o, Known.Clean(new[] { to[0] })[0], StringComparison.OrdinalIgnoreCase))) return "Another entry has this name already.";
                settings.Known.Change(n.Name, new KnownName(to[0]) { Called = Each(to[1]), Misheard = Each(to[2]) });
                return null;
            })).ToList());
        facts.Show(settings.Facts.AsEnumerable().Reverse().Select(f => new Shelf.Item(f, f,
            () => Safe(f), Delete: () => settings.DropFact(f), Fields: new[] { ("Fact", Outgoing.Clean(f), "") },
            Change: to => Lasting.Refused(to[0]) ?? Settings.Unfit(to[0]) ?? (settings.RewordFact(f, to[0]) ? null : "Another fact says this already."))).ToList());
    }

    private CheckBox RuleSwitch(string rule, bool on)
    {
        var words = Safe(rule);
        if (!on) ((TextBlock)words.Children[0]).Foreground = Look.Soft;
        var c = new CheckBox { Content = words, IsChecked = on };
        AutomationProperties.SetName(c, Outgoing.Clean(rule));
        AutomationProperties.SetHelpText(c, on ? "This rule is on." : "This rule is off.");
        c.Click += (_, _) =>
        {
            if (settings.Turn(rule, !on)) { rules.Say(null); Keep(); }
            else { c.IsChecked = on; rules.Say($"{Standing.Most} rules are on already. Turn one off or delete one first."); }
        };
        return c;
    }

    /// <summary>The words without a password that is in them, and what to do about it.</summary>
    private static StackPanel Safe(string words)
    {
        var s = new StackPanel { Children = { Words(Outgoing.Clean(words), true) } };
        if (Outgoing.Holds(words)) s.Children.Add(Words("A password or code is saved in this. It is taken out of all that Onyx sends. Delete this line, and change that password where it is used.", false));
        return s;
    }

    private static StackPanel NameWords(KnownName n)
    {
        var s = new StackPanel { Children = { Words(n.Name, true) } };
        if (n.Called.Count > 0) s.Children.Add(Words("Also called " + string.Join(", ", n.Called), false));
        if (n.Misheard.Count > 0) s.Children.Add(Words("Misheard as " + string.Join(", ", n.Misheard), false));
        return s;
    }

    /// <summary>Takes over what stands in a line that is being changed.</summary>
    private void Finish() { foreach (var list in new[] { rules, names, facts }) list?.Finish(); }

    // ---- the one undo ------------------------------------------------------------------------------------------

    /// <summary>Under every page: what was deleted last, and the button that brings it back. It stays until something else is deleted.</summary>
    private Border Offer()
    {
        shown = null;
        offered = new TextBlock { FontSize = 14.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        AutomationProperties.SetLiveSetting(offered, AutomationLiveSetting.Polite);
        undo = Press("Undo", Undo);
        undo.ToolTip = "Ctrl+Z";
        DockPanel.SetDock(undo, Dock.Right);
        return offer = new Border { Margin = new Thickness(0, 0, 0, 16), Visibility = Visibility.Collapsed, Child = Notice(new DockPanel { Children = { undo, offered } }) };
    }

    private bool Offers() => offer.Visibility == Visibility.Visible;

    private void RefreshOffer()
    {
        var gone = settings.Gone is { } g && g.At >= opened ? g : null;
        if (gone == shown) return;
        var keyboard = undo.IsKeyboardFocused;
        shown = gone;
        offer.Visibility = gone is null ? Visibility.Collapsed : Visibility.Visible;
        if (gone is null) { if (keyboard) Rest(); return; }
        offered.Text = "Deleted " + gone.What.ReplaceLineEndings(" ");
        offered.ToolTip = offered.Text;
        UIElementAutomationPeer.CreatePeerForElement(offered)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        Look.Come(offer, 0);
        // The button that was pressed is gone, and the keyboard would be nowhere. Who writes meanwhile, while a voice deletes, stays where they are.
        if (IsKeyboardFocusWithin && Keyboard.FocusedElement is not TextBox { IsVisible: true }) Dispatcher.BeginInvoke(DispatcherPriority.Input, () => undo.Focus());
    }

    private void Undo()
    {
        if (settings.Undo()) Keep();
        else offered.Text = "There is no room for it any more. Delete something else first.";
        Refresh();
    }

    // ---- one list ----------------------------------------------------------------------------------------------

    /// <summary>The lines of a list, and apart from them the box to write a new one in (<see cref="New"/>). One line at a time can be changed, right where it stands.</summary>
    private sealed class Shelf : StackPanel
    {
        /// <param name="Id">Its own words, which no other line has.</param>
        /// <param name="Looks">All that shows of it. When this changes, the line is made anew.</param>
        /// <param name="Fields">The boxes to change it in: the name, what is in it, and what an empty one says. The first may not be empty.</param>
        /// <param name="Change">Takes what stands in them. Not null: why it cannot.</param>
        public sealed record Item(string Id, string Looks, Func<FrameworkElement> Show, Action Delete, (string Name, string Text, string Hint)[] Fields, Func<string[], string?> Change);

        /// <summary>So many lines are made at once, as on the page Memory.</summary>
        private const int Batch = 12;
        private readonly string kind;
        private readonly int longest;
        private readonly Action saved, refresh;
        private readonly TextBox box;
        private readonly TextBlock problem = Note("");
        private readonly StackPanel list = new();
        /// <summary>The box for a new one, its button, and why it cannot be kept.</summary>
        public StackPanel New { get; } = new();
        private readonly TextBlock none;
        private readonly Dictionary<string, (string Looks, FrameworkElement Line)> lines = new(StringComparer.Ordinal);
        private IReadOnlyList<Item> items = Array.Empty<Item>();
        private bool filling;
        /// <summary>The line that is being changed, and what takes over its boxes.</summary>
        private string? open;
        private Action? take;

        /// <param name="add">Keeps a new one. Not null: why it cannot.</param>
        public Shelf(string kind, int longest, string hint, Func<string, string?> add, Action saved, Action refresh)
        {
            (this.kind, this.longest, this.saved, this.refresh) = (kind, longest, saved, refresh);
            box = new TextBox { Tag = hint, MaxLength = longest };
            AutomationProperties.SetName(box, "New " + kind);
            void Add()
            {
                var text = box.Text.Trim();
                if (text.Length == 0) { box.Focus(); return; }
                var wrong = add(text);
                Say(wrong);
                if (wrong is null) { box.Clear(); saved(); }
                box.Focus();
            }
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Add(); e.Handled = true; } };
            var plus = Press("Add", Add);
            AutomationProperties.SetName(plus, "Add " + kind);
            plus.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(plus, Dock.Right);
            (problem.Foreground, problem.Visibility) = (Look.Warn, Visibility.Collapsed);
            AutomationProperties.SetLiveSetting(problem, AutomationLiveSetting.Assertive);
            none = new() { Text = $"No {kind}s yet.", Foreground = Look.Soft };
            New.Children.Add(new DockPanel { Margin = new Thickness(0, 14, 0, 0), Children = { plus, box } }); New.Children.Add(problem);
            Children.Add(none); Children.Add(list);
        }

        public void Say(string? wrong)
        {
            (problem.Text, problem.Visibility) = (wrong ?? "", wrong is null ? Visibility.Collapsed : Visibility.Visible);
            if (wrong is not null) UIElementAutomationPeer.CreatePeerForElement(problem)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        /// <summary>What is wrong stands where the owner writes: under the box for a new one, or in the line that is being changed.</summary>
        private void Tell(Panel at, int place)
        {
            (problem.Parent as Panel)?.Children.Remove(problem);
            at.Children.Insert(place, problem);
        }

        public void Show(IReadOnlyList<Item> now)
        {
            items = now;
            none.Visibility = now.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var (id, line) in lines.Where(l => !now.Any(n => n.Id == l.Key)).ToList())
            {
                lines.Remove(id);
                if (id == open) { (open, take) = (null, null); Tell(New, 1); }
                Look.Fold(line.Line, false, () => list.Children.Remove(line.Line));
            }
            int place = 0, made = 0;
            foreach (var item in now)
            {
                // While somebody writes in it, it stays as it is.
                var looks = item.Id == open ? "open" : item.Looks;
                if (lines.TryGetValue(item.Id, out var there))
                {
                    place = list.Children.IndexOf(there.Line);
                    if (there.Looks != looks)
                    {
                        var keyboard = there.Line.IsKeyboardFocusWithin;
                        list.Children.RemoveAt(place);
                        list.Children.Insert(place, (lines[item.Id] = (looks, Make(item))).Line);
                        if (keyboard && item.Id != open) lines[item.Id].Line.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                    }
                    place++;
                    continue;
                }
                if (made++ == Batch) { More(); break; }
                list.Children.Insert(place++, (lines[item.Id] = (looks, Make(item))).Line);
            }
        }

        private void More()
        {
            if (filling) return;
            filling = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { filling = false; Show(items); });
        }

        private Border Make(Item item) => new() { Child = item.Id == open ? Boxes(item) : Still(item), BorderBrush = Look.Shade("Track"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 7, 0, 7) };

        private DockPanel Still(Item item)
        {
            Button Act(string name, Action act)
            {
                var b = Press(name, act);
                AutomationProperties.SetName(b, $"{name}: {Outgoing.Clean(item.Id)}");
                (b.Style, b.Padding, b.VerticalAlignment) = (Look.Style("Quiet"), new Thickness(10, 4, 10, 4), VerticalAlignment.Center);
                return b;
            }
            var acts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0), Children = { Act("Edit", () => Edit(item)), Act("Delete", () => { item.Delete(); Say(null); saved(); }) } };
            DockPanel.SetDock(acts, Dock.Right);
            var words = item.Show();
            (words.VerticalAlignment, words.Margin) = (VerticalAlignment.Center, new Thickness(0, 5, 0, 5));
            return new DockPanel { MinHeight = 34, Children = { acts, words } };
        }

        private void Edit(Item item)
        {
            Finish();
            // Finish may have given this one other words, or not be over because of what stands in it.
            if (open is not null) return;
            open = item.Id;
            Show(items);
            var line = lines[item.Id].Line;
            line.BringIntoView();
            line.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => line.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)));
        }

        /// <summary>Takes over what stands in the boxes, if a line is being changed.</summary>
        public void Finish() => take?.Invoke();

        private StackPanel Boxes(Item item)
        {
            var boxes = item.Fields.Select((f, i) => new TextBox { Text = f.Text, Tag = f.Hint, MaxLength = i == 0 ? longest : 0 }).ToArray();
            void Close() { (open, take) = (null, null); Say(null); Tell(New, 1); }
            take = () =>
            {
                var to = boxes.Select(b => b.Text.Trim()).ToArray();
                if (to.SequenceEqual(item.Fields.Select(f => f.Text))) { Close(); Show(items); return; }
                if (to[0].Length == 0) { Say($"A {kind} needs some words. To take it away, use Delete."); return; }
                if (item.Change(to) is { } wrong) { Say(wrong); return; }
                Close();
                // The new words stand where the old ones did, so the line does not leave and come.
                if (lines.Remove(item.Id, out var line)) lines[items.Any(i => i.Id == to[0]) ? item.Id : to[0]] = ("", line.Line);
                saved(); refresh();
            };
            var mine = take;
            var done = Press("Done", mine);
            done.Style = Look.Prominent;
            var cancel = Press("Cancel", () => { Close(); Show(items); });
            cancel.Margin = new Thickness(8, 0, 0, 0);
            var all = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            for (var i = 0; i < boxes.Length; i++) all.Children.Add(Above(item.Fields[i].Name, boxes[i]));
            all.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0), Children = { done, cancel } });
            Say(null);
            Tell(all, boxes.Length);
            all.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { Close(); Show(items); e.Handled = true; }
                else if (e.Key == Key.Enter && e.OriginalSource is TextBox) { mine(); e.Handled = true; }
            };
            // Whoever clicks elsewhere is done with it. Later, for the click has to arrive first.
            all.IsKeyboardFocusWithinChanged += (_, e) => { if (e.NewValue is false) all.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { if (take == mine && !all.IsKeyboardFocusWithin) mine(); }); };
            return all;
        }
    }
}
