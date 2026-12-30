using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Onyx.Core;

namespace Onyx.App;

/// <summary>What the window can do to the owner's lists, and the one undo of a delete, whoever did it: the window or a voice.</summary>
internal sealed partial class Settings
{
    /// <summary>Something that was deleted.</summary>
    /// <param name="What">In words for the owner.</param>
    /// <param name="Back">Puts it back. False: there is no room any more.</param>
    /// <param name="Said">It is what the owner said, which they wanted off this PC. So nobody keeps it for longer than the window is open.</param>
    public sealed record Taken(string What, Func<bool> Back, bool Said = false)
    {
        public long At { get; } = Environment.TickCount64;
        /// <summary>For so long "undo that" can still mean it.</summary>
        public bool Fresh => Environment.TickCount64 - At < 120_000;
    }

    /// <summary>The last delete, until it is undone or another one comes.</summary>
    [JsonIgnore] public Taken? Gone { get; set; }

    /// <summary>True: what was deleted last is there again.</summary>
    public bool Undo()
    {
        if (Gone is not { } gone || !gone.Back()) return false;
        Gone = null;
        return true;
    }

    /// <summary>Copies of the settings that older versions or a repair left beside them, and that hold a password in a rule or a fact. They are only read. The second one that every save writes is no copy from before: it changes with the settings. For Windows the pattern fits the settings themselves too, and those are never one of them.</summary>
    public static List<string> CopiesWithSecrets()
    {
        static bool Any(JsonElement e) => e.ValueKind switch
        {
            JsonValueKind.String => Outgoing.Holds(e.GetString()!),
            JsonValueKind.Array => e.EnumerateArray().Any(Any),
            JsonValueKind.Object => e.EnumerateObject().Any(p => Any(p.Value)),
            _ => false,
        };
        static bool Holds(string file)
        {
            try
            {
                var text = System.IO.File.ReadAllText(file);
                try { using var all = JsonDocument.Parse(text); return Any(all.RootElement); }
                // One that was damaged is read as it stands.
                catch (JsonException) { return Outgoing.Holds(text); }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }
        return Directory.Exists(Folder) ? Directory.EnumerateFiles(Folder, "settings.json.*").Where(f => !f.Equals(File, StringComparison.OrdinalIgnoreCase) && !f.Equals(Twin, StringComparison.OrdinalIgnoreCase) && Holds(f)).ToList() : new();
    }

    private List<string> off = new();
    /// <summary>Rules that rest. They stay out of <see cref="Rules"/>, so nothing that reads those can take one for a rule.</summary>
    [JsonPropertyName("rulesOff")] public List<string> RulesOff { get => off.Except(Rules, StringComparer.OrdinalIgnoreCase).ToList(); set => off = Standing.Clean(value); }

    /// <summary>Lets a rule rest, or takes it up again. False: too many are on already.</summary>
    public bool Turn(string rule, bool on)
    {
        if (on && Rules.Count >= Standing.Most) return false;
        (Rules, RulesOff) = on ? (Rules.Append(rule).ToList(), RulesOff.Where(r => r != rule).ToList()) : (Rules.Where(r => r != rule).ToList(), RulesOff.Prepend(rule).ToList());
        Save();
        return true;
    }

    /// <summary>Other words for a rule, in its place. False: no words, or another rule has them.</summary>
    public bool Reword(string rule, string to)
    {
        if (Standing.Clean(new[] { to }) is not [var words] || Rules.Concat(RulesOff).Any(r => r != rule && string.Equals(r, words, StringComparison.OrdinalIgnoreCase))) return false;
        List<string> With(List<string> all) => all.Select(r => r == rule ? words : r).ToList();
        (Rules, RulesOff) = (With(Rules), With(RulesOff));
        Save();
        return true;
    }

    /// <summary>The same for a fact.</summary>
    public bool RewordFact(string fact, string to)
    {
        if (Lasting.Clean(new[] { to }) is not [var words] || Facts.Any(f => f != fact && string.Equals(f, words, StringComparison.OrdinalIgnoreCase))) return false;
        Facts = Facts.Select(f => f == fact ? words : f).ToList();
        Save();
        return true;
    }

    private (List<string> Rules, List<string> Off, IReadOnlyList<KnownName> Names, List<string> Facts)? was;

    /// <summary>Looks at every save for what is no longer there. So a delete can be undone whichever way it came, and a new way needs nothing for it.</summary>
    private void Notice()
    {
        var (before, now) = (was, (Rules, RulesOff, Known.All, Facts));
        was = now;
        if (before is not { } b) return;
        static string Name(KnownName n) => n.Name;
        static string Itself(string s) => s;
        // Each at the place it had.
        static List<T> Again<T>(IEnumerable<T> all, IReadOnlyList<T> before, IEnumerable<T> lost)
        {
            var list = all.ToList();
            foreach (var one in lost) list.Insert(Math.Min(before.ToList().IndexOf(one), list.Count), one);
            return list;
        }
        void Lost<T>(IEnumerable<T> had, IEnumerable<T> has, Func<T, string> key, string one, string many, Func<List<T>, bool> back)
        {
            var (old, there) = (had.ToList(), has.Select(key).ToHashSet(StringComparer.OrdinalIgnoreCase));
            var lost = old.Where(o => !there.Contains(key(o))).ToList();
            // Something new in its place is a change, no delete.
            if (lost.Count == 0 || there.Count > old.Count - lost.Count) return;
            Gone = new(lost.Count == 1 ? $"{one} “{Outgoing.Clean(key(lost[0]))}”" : $"{lost.Count} {many}", () => back(lost));
        }
        Lost(b.Rules.Concat(b.Off), now.Rules.Concat(now.RulesOff), Itself, "the rule", "rules", lost =>
        {
            var (on, rests) = (Again(Rules, b.Rules, lost.Where(b.Rules.Contains)), Again(RulesOff, b.Off, lost.Where(b.Off.Contains)));
            if (on.Count > Standing.Most || rests.Count > Standing.Most) return false;
            (Rules, RulesOff) = (Standing.Clean(on), rests);
            Save();
            return true;
        });
        Lost(b.Names, now.All, Name, "the name", "names", lost =>
        {
            // Somebody the owner wrote to meanwhile is on the list again, only without what else they are called.
            var all = Again(Known.All.Where(n => !lost.Exists(l => string.Equals(l.Name, n.Name, StringComparison.OrdinalIgnoreCase))), b.Names, lost);
            if (all.Count > Known.Most) return false;
            Known.Set(all);
            return true;
        });
        Lost(b.Facts, now.Facts, Itself, "the fact", "facts", lost =>
        {
            var all = Again(Facts, b.Facts, lost);
            if (all.Count > Lasting.Most) return false;
            Facts = Lasting.Clean(all);
            Save();
            return true;
        });
    }
}
