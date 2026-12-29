using System.Text.Json;
using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>A click that is not one plain left click. <paramref name="Held"/> is "" or keys such as "ctrl+shift".</summary>
public sealed record Tap(string Button = "left", int Count = 1, string Held = "")
{
    public IReadOnlyList<string> Keys => Held.Length == 0 ? Array.Empty<string>() : Held.Split('+');
}

/// <summary>Where a mouse step goes: control <paramref name="N"/> of the list, or a place in the newest picture. All empty: where the pointer is.</summary>
public readonly record struct Spot(int? N, int? X = null, int? Y = null)
{
    internal static Spot? Parse(string s)
    {
        var bits = Regex.Split(s.Trim(), "[ ,]+").Select(Text.Int).ToList();
        return bits switch
        {
            [int n] when n > 0 => new Spot(n),
            [int x, int y] when x >= 0 && y >= 0 => new Spot(null, x, y),
            _ => null,
        };
    }
}

/// <summary>The steps that use the whole mouse, and the one that fills a table.</summary>
public abstract partial record Step
{
    /// <summary>Press, move, let go. <paramref name="What"/> is the AI's name for it: "report.docx to Archive".</summary>
    public sealed record Drag(Spot From, Spot To, string What) : Step;
    /// <summary>One stroke in picture pixels. Line and box: X1 Y1 X2 Y2. Circle: X Y RX RY. Path: X Y of every point.</summary>
    public sealed record Draw(string Shape, IReadOnlyList<int> Numbers) : Step
    {
        public bool Equals(Draw? other) => other is not null && Shape == other.Shape && Core.Text.SeqEq(Numbers, other.Numbers);
        public override int GetHashCode() => HashCode.Combine(Shape, Core.Text.SeqHash(Numbers));
    }
    /// <summary>Moves the pointer there and leaves it, for menus and tooltips.</summary>
    public sealed record Hover(Spot At) : Step;
    /// <summary>A table at the selected cell: tabs between cells, line breaks between rows.</summary>
    public sealed record Fill(string Text) : Step;
    /// <summary>Opens an Office app and a blank file in it. Only from the owner's words (<see cref="MouseTalk"/>).</summary>
    public sealed record Fresh(string App) : Step;
    /// <summary>One of the steps above, written wrong. The AI hears why; nothing is guessed.</summary>
    public sealed record Bad(string Why) : Step;

    private const string TapWord = "(right|double|triple|middle|ctrl|shift|alt)";
    private static readonly Regex Taps = Core.Text.Rx($"(?i)^(?:{TapWord}[ +]+)+");

    /// <summary>Null for every line that is not one of these, so all other lines are read as before.</summary>
    private static Step? Mouse(string verb, string rest)
    {
        switch (verb)
        {
            case "click" or "point" when Taps.Match(rest + " ") is { Success: true } m:
            {
                var wrong = new Bad($"write {verb} right {(verb == "click" ? "12" : "640 210")} \"name\", with one of right, double, triple or middle, and ctrl, shift or alt");
                var said = m.Groups[1].Captures.Select(c => c.Value.ToLowerInvariant()).ToList();
                var button = said.Where(w => !Keys.Modifiers.Contains(w)).ToList();
                if (button.Count > 1 || said.Distinct().Count() != said.Count) return wrong;
                var tap = new Tap(button is ["right" or "middle"] ? button[0] : "left", button is ["double"] ? 2 : button is ["triple"] ? 3 : 1,
                                  string.Join("+", Keys.Modifiers.Where(said.Contains)));
                return Parse($"{verb} {(rest + " ")[m.Length..]}") switch { Click { N: > 0 } c => c with { With = tap }, Point p => p with { With = tap }, _ => wrong };
            }
            case "scroll" when Core.Text.Rx(@"(?i)^(left|right)\b|\sat(\s|$)").IsMatch(rest):
            {
                var m = Core.Text.Rx(@"(?i)^(up|down|left|right)(?:\s+(\d{1,3}))?(?:\s+at\s+(.+))?$").Match(rest);
                var at = m.Groups[3].Success ? Labelled(m.Groups[3].Value).Spot : null;
                if (!m.Success || (m.Groups[3].Success && at is null)) return new Bad("write scroll right 9, or scroll down 9 at 12 (a control number, or X Y in the picture)");
                var way = m.Groups[1].Value.ToLowerInvariant();
                var n = m.Groups[2].Success ? Math.Clamp(int.Parse(m.Groups[2].Value), 1, 60) : 9;
                return new Scroll(way is "down" or "right" ? n : -n, way is "left" or "right", at);
            }
            case "hover": return Labelled(rest).Spot is { } over ? new Hover(over) : new Bad("write hover 12, or hover 640 210");
            case "drag":
            {
                var quote = rest.IndexOf('"');
                var what = quote > 0 ? Core.Text.TrimSpaces(Unquote(rest[quote..]) ?? "") : "";
                var ends = Core.Text.Rx(@"(?i)\s+to\s+").Split(quote > 0 ? rest[..quote] : rest);
                if (what.Length > 0 && ends.Length == 2 && Spot.Parse(ends[0]) is { } from && Spot.Parse(ends[1]) is { } to && from != to) return new Drag(from, to, what);
                return new Bad("write drag 12 to 14 \"what to where\", or with X Y in the picture for one or both places, which must differ");
            }
            case "draw": return (Step?)Stroke(rest) ?? new Bad($"write draw line X1 Y1 X2 Y2, draw box X1 Y1 X2 Y2, draw circle X Y R, or draw path X Y, X Y, X Y with at most {MostPoints} points");
            case "fill": return Table(rest) is { Length: > 0 } cells ? new Fill(cells) : new Bad("write fill \"a\\tb\\nc\\td\"");
            default: return null;
        }
    }

    /// <summary>The number of a control that does not have the name a drag gives it, or null. The name fits as for a click (<see cref="Fits"/>).</summary>
    public static int? Misnamed(Drag d, IReadOnlyList<Target> list)
    {
        bool Is(Spot at, string name) => at.N is not { } n || n > list.Count || list[n - 1].Label.Length == 0 || Fits(Core.Text.TrimSpaces(name), list[n - 1]);
        // A name can hold a " to " of its own, so every one is tried.
        var cuts = Regex.Matches(d.What, @"(?i)\s+to\s+").Select(m => (From: d.What[..m.Index], To: d.What[(m.Index + m.Length)..])).DefaultIfEmpty((From: d.What, To: "")).ToList();
        if (cuts.Any(c => Is(d.From, c.From) && Is(d.To, c.To))) return null;
        return cuts.Any(c => Is(d.From, c.From)) ? d.To.N : d.From.N;
    }

    /// <summary>A place, with or without a name after it.</summary>
    private static (Spot? Spot, string? Name) Labelled(string s)
    {
        var quote = s.IndexOf('"');
        var name = quote > 0 ? Unquote(s[quote..]) : null;
        return quote >= 0 && name is null ? (null, null) : (Core.Spot.Parse(quote > 0 ? s[..quote] : s), name);
    }

    private const int MostPoints = 400;

    private static Draw? Stroke(string rest)
    {
        // A name after the numbers does no harm.
        rest = Core.Text.Rx("\\s*\"[^\"]*\"$").Replace(rest, "");
        var bits = Core.Text.Split(rest, ' ', 1);
        if (bits.Count != 2) return null;
        var shape = bits[0].ToLowerInvariant();
        static List<int>? Ints(string s)
        {
            var all = Regex.Split(s.Trim(), "[ ,]+").Select(Core.Text.Int).ToList();
            return all.All(n => n is >= 0 and < 100_000) ? all.Select(n => n!.Value).ToList() : null;
        }
        switch (shape)
        {
            case "line" or "box": return Ints(bits[1]) is { Count: 4 } n ? new Draw(shape, n) : null;
            case "circle":
                return Ints(bits[1]) switch
                {
                    [var x, var y, > 0 and var r] => new Draw(shape, new[] { x, y, r, r }),
                    [var x, var y, > 0 and var rx, > 0 and var ry] => new Draw(shape, new[] { x, y, rx, ry }),
                    _ => null,
                };
            case "path":
            {
                var points = bits[1].Split(',').Select(Ints).ToList();
                return points.Count is >= 2 and <= MostPoints && points.All(p => p is { Count: 2 }) ? new Draw(shape, points.SelectMany(p => p!).ToList()) : null;
            }
            default: return null;
        }
    }

    /// <summary>The text of fill. Quotes inside a formula are often not escaped, which is not valid JSON: then the escapes are read one by one.</summary>
    private static string? Table(string s)
    {
        if (s.Length < 2 || s[0] != '"' || s[^1] != '"') return null;
        string text;
        try { text = JsonSerializer.Deserialize<string>(s.Replace("\t", "\\t")) ?? ""; }
        catch (JsonException) { text = Core.Text.Rx(@"\\(.)").Replace(s[1..^1], m => m.Groups[1].Value switch { "t" => "\t", "n" => "\n", "r" => "", var c => c }); }
        return text.Replace("\r\n", "\n").TrimEnd('\n');
    }
}
