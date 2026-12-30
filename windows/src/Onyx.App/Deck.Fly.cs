using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Onyx.App;

/// <summary>What drops down over the dashboard: the places behind the gear, quick controls behind the sliders, and what to know before a test session.</summary>
internal sealed partial class Deck
{
    private const string Sun = "M9,5.5 A3.5,3.5 0 1 1 8.99,5.5 Z M9,1.2 L9,3 M9,15 L9,16.8 M1.2,9 L3,9 M15,9 L16.8,9 M3.5,3.5 L4.8,4.8 M13.2,13.2 L14.5,14.5 M3.5,14.5 L4.8,13.2 M13.2,4.8 L14.5,3.5", Wave = "M2,7 L2,11 M5.5,4 L5.5,14 M9,2 L9,16 M12.5,5 L12.5,13 M16,7.5 L16,10.5",
        Bolt = "M10.5,1.5 L3.5,10.5 L8.5,10.5 L7.5,16.5 L14.5,7.5 L9.5,7.5 Z", Bubble = "M2,3 L16,3 L16,12 L8.5,12 L5,15.5 L5,12 L2,12 Z", Hexagon = "M9,1.8 L15.3,5.4 L15.3,12.6 L9,16.2 L2.7,12.6 L2.7,5.4 Z M9,6.4 A2.6,2.6 0 1 1 8.99,6.4 Z",
        Lens = "M2,5 L5.5,5 L7,3 L11,3 L12.5,5 L16,5 L16,14.5 L2,14.5 Z M9,6.8 A2.7,2.7 0 1 1 8.99,6.8 Z";
    private const string Setup = "setup", Quick = "quick", Consent = "consent";
    /// <summary>Which one is open. Null: none.</summary>
    private string? open;
    private readonly Dictionary<string, (Border Plate, Button By)> flies = new();
    private readonly Dictionary<string, Button> openers = new();
    /// <summary>What each line says now, whether it is on (null: it is no switch), and whether the owner is there.</summary>
    private readonly List<(Button Press, Border Bar, string Name, Func<(string Says, bool? On, bool Here)> Now)> rows = new();

    private IEnumerable<Border> Flyouts()
    {
        var s = main.Settings;
        var places = new StackPanel();
        foreach (var place in new[] { null, "Mind", "Mega", "Memory", Eye, "Settings" }) Line(places, place ?? "Core", () => ((place ?? "Core"), null, Place == place), () => Go(place));
        Line(places, "Recordings", () => ("Recordings", null, false), () => { Fly(null); main.OpenPage("Recordings"); });
        places.Children.Add(new Ruler { Margin = new Thickness(6, 6, 6, 3) });
        Toggle(places, "Only my voice", () => s.OnlyMe, on => s.OnlyMe = on);
        Toggle(places, "Spoken replies", () => s.Speak, on => s.Speak = on);
        Toggle(places, "New notifications", () => s.Notices, on => s.Notices = on);
        yield return Plate(Setup, HorizontalAlignment.Left, 230, places);

        var quick = new StackPanel();
        Line(quick, "Full screen", () => ((Full ? "Leave full screen" : "Full screen") + "  [F11]", null, false), () => { Fly(null); Fullscreen(!Full); }, Corners);
        Line(quick, "Load a file", () => ("Load a file", null, false), () => { Fly(null); PickFile(); }, Plus);
        Toggle(quick, "Morning brief", () => s.Brief, on => s.Brief = on, glyph: Sun);
        // In Push to Talk nothing listens for the name.
        Toggle(quick, "Wake word", () => s.WakeWord && s.OpenMic, on => { s.WakeWord = on; if (on && !s.OpenMic) main.SetOpenMic(true, "the wake word"); main.Tells(on ? "I listen only after “Onyx”" : "Wake word off: just talk"); }, glyph: Wave);
        Line(quick, "Wake now", () => ("Wake now", null, false), () => { Fly(null); if (s.OpenMic) main.WakeNow(); else { hold.Focus(); Held(true); } }, Bolt);
        Toggle(quick, "Push to talk", () => !s.OpenMic, on => main.SetOpenMic(!on, "the dashboard"), false, Microphone);
        Toggle(quick, "Talk over it", () => s.TalkOver, on => s.TalkOver = on, glyph: Bubble);
        Line(quick, "Hud", () => ("HUD: " + (s.Hud == "reactor" ? "reactor core" : "sphere"), null, false), () => { main.Toggled(() => s.Hud = s.Hud == "reactor" ? "sphere" : "reactor"); main.Tells(s.Hud == "reactor" ? "HUD switched to the reactor core" : "HUD switched to the sphere"); RefreshFly(); }, Hexagon);
        Line(quick, "Type a request", () => ("Type a request" + (main.TypeCombo is { } c ? $"  [{c.Name}]" : ""), null, false), () => { Fly(null); main.OpenAsk(); }, Arrow);
        Toggle(quick, "Camera", () => s.Sight, main.SetSight, false, Lens);
        Line(quick, "Recordings folder", () => ("Recordings folder", null, false), () => { Fly(null); main.OpenTests(); }, Folder);
        Line(quick, "Logs folder", () => ("Logs folder", null, false), () => { Fly(null); main.OpenLogs(); }, Page);
        yield return Plate(Quick, HorizontalAlignment.Left, 260, quick);
        yield return ConsentPlate();
        RefreshFly();
    }

    private void Toggle(Panel into, string name, Func<bool> on, Action<bool> set, bool keep = true, string? glyph = null) =>
        Line(into, name, () => ($"{name}: {(on() ? "on" : "off")}", on(), false), () => { if (keep) main.Toggled(() => set(!on())); else set(!on()); RefreshFly(); }, glyph);

    private void Line(Panel into, string name, Func<(string Says, bool? On, bool Here)> now, Action act, string? glyph = null)
    {
        var bar = new Border { Width = 3, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-10, -4, 0, -4) };
        var holds = new Grid { Children = { bar, new Caps("", 12) { Margin = new Thickness(glyph is null ? 4 : 28, 0, 0, 0) } } };
        if (glyph is not null) { var sign = Glyph.Of(glyph, 14); (sign.HorizontalAlignment, sign.Margin) = (HorizontalAlignment.Left, new Thickness(5, 0, 0, 0)); holds.Children.Add(sign); }
        var b = Press(holds, name, act);
        (b.Style, b.Padding, b.MinHeight, b.Margin) = (Look.Style("Row"), new Thickness(10, 4, 10, 4), 27, new Thickness(0, 0, 0, 2));
        rows.Add((b, bar, name, now));
        into.Children.Add(b);
    }

    private Border Plate(string name, HorizontalAlignment side, double wide, UIElement holds)
    {
        KeyboardNavigation.SetTabNavigation(holds, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetDirectionalNavigation(holds, KeyboardNavigationMode.Cycle);
        var plate = new Cut
        {
            Background = Look.Shade("List"), BorderBrush = Look.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12, 0, 12, 0), Padding = new Thickness(8), Margin = new Thickness(0, 4, side == HorizontalAlignment.Right ? Gap : 0, 4),
            // The lines of a menu are as wide as their longest words. What wraps needs a width.
            Width = side == HorizontalAlignment.Right ? wide : double.NaN, MinWidth = wide, MaxWidth = 500, HorizontalAlignment = side, VerticalAlignment = side == HorizontalAlignment.Right ? VerticalAlignment.Bottom : VerticalAlignment.Top, Visibility = Visibility.Collapsed,
            Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = holds },
        };
        Grid.SetColumnSpan(plate, 2);
        flies[name] = (plate, openers[name]);
        return plate;
    }

    /// <summary>Opens one, or closes the one that is open (null). The keyboard goes in, and back to the button.</summary>
    private void Fly(string? name)
    {
        if (name == open) return;
        var was = open;
        open = name;
        foreach (var (n, (plate, _)) in flies) plate.Visibility = n == name ? Visibility.Visible : Visibility.Collapsed;
        RefreshFly();
        if (name is not null) { flies[name].Plate.UpdateLayout(); flies[name].Plate.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); }
        else if (was is not null && flies[was].By.IsVisible) flies[was].By.Focus();
    }

    private static bool Within(DependencyObject at, DependencyObject of)
    {
        for (var up = at; up is not null; up = up is Visual ? VisualTreeHelper.GetParent(up) : LogicalTreeHelper.GetParent(up)) if (up == of) return true;
        return false;
    }

    private void RefreshFly()
    {
        foreach (var (press, bar, name, now) in rows)
        {
            var (says, on, here) = now();
            ((Caps)((Grid)press.Content).Children[1]).Text = says.ToUpperInvariant();
            AutomationProperties.SetName(press, on is null ? name + (here ? ", you are here" : "") : says);
            // The word beside it says it too.
            var of = here ? Look.Accent : on switch { true => Look.Shade("Live"), false => Look.Soft, _ => Look.Shade("Rim") };
            (bar.Background, press.Background) = (of, here ? Look.Shade("Chosen") : on == true && !Look.Plain ? Look.Shade("LiveFill") : Look.Shade("Fill"));
            if (on is null && !here) press.ClearValue(ForegroundProperty); else press.Foreground = here ? Look.Shade("Lit") : of;
        }
        whole.ToolTip = Full ? "Leave full screen (F11)" : "Full screen (F11)";
        AutomationProperties.SetName(whole, (string)whole.ToolTip);
        // As a usual window it has those of Windows.
        least.Visibility = shut.Visibility = Full ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The line of the place that shows is lit.</summary>
    private void Light() => RefreshFly();
}
