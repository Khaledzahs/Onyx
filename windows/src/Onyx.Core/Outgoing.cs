using System.Text;
using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>
/// The last thing that a text passes before it leaves this PC: <see cref="ClaudeSession"/>, <see cref="ServerSession"/> and <see cref="MegaSession"/>
/// send nothing that was not through <see cref="Clean"/>, so a retry, a rule, a remembered thing or a restored setting cannot go around it.
/// The value of a password, code, key or token is taken out and the words around it stay, so numbered rules keep their numbers.
/// </summary>
public static partial class Outgoing
{
    /// <summary>What stands in place of a secret. The AI is told nothing else about it, and a step that carries this is never typed (<see cref="Masked"/>).</summary>
    public const string Mask = "[secret-hidden]";
    /// <summary>What the owner hears when their own words held one.</summary>
    public const string Refusal = "There is a password or a code in that, so it stays on this PC and I didn't send it. Say it again without the secret, and type that part yourself.";

    // shortcut: it goes by the words that announce a secret, and by what known keys look like. One that nothing announces, one in a picture, and one that is
    // split over two messages are not seen. When that is not enough: a store of the owner's own secrets that every text is compared with.
    private const string L = @"(?<!\p{L})", R = @"(?!\p{L})", Gap = @"[^\S\n]+",
        Strong = @"(?:pass[ _-]?(?:word|code|phrase)s?|passwd|pwd|(?:api|secret|private|encryption|recovery|client|access|product|licen[cs]e)[ _-]?(?:access[ _-]?)?(?:key|token|secret)|(?:ال)?باس ?وو?رد(?:ي|ه|ها)?|كلم[ةه] (?:ال)?(?:سر|مرور)|(?:الرقم|رقمي) السري)",
        Weak = @"(?:pin(?:[ _-]?(?:code|number))?|otp|cvv|cvc|(?:(?:auth|bearer|refresh|session)[ _-]?)?token|secret|(?:access|security|verification|one[ -]time|log ?in|door|gate|alarm|safe|unlock|sim|entry|2fa)[ _-]?code|(?:رمز|كود) (?:الدخول|التحقق|السري))",
        // "The password manager is Bitwarden" gives nothing away.
        Thing = @"(?![ _-]*(?:manager|field|box|page|screen|reset|polic|security|safety|hygiene|protect|generator|hint|prompt|dialog|window|entry|length|strength|rule|requirement|option|setting|button|link|email)\p{L}*)",
        Between = @"(?:[^\S\n]+(?!(?:and|or|but|so|because|then|when|if|while|و|او|لكن)(?!\p{L}))[\w'’&/@-]+(?:\.\w+)*)",
        Number = @"(?:zero|oh|one|two|three|four|five|six|seven|eight|nine|double|triple|صفر|واحد|اثنين|ثلاثة|ثلاثه|اربعة|اربعه|أربعة|خمسة|خمسه|ستة|سته|سبعة|سبعه|ثمانية|ثمانيه|تسعة|تسعه)(?!\p{L})",
        // "My password is, uh, Tiger99", as speech recognition writes a pause.
        Um = @"(?:u+h+|u+m+|erm?|it['’]?s|it is|that['’]?s|هو|هي)(?=[\s,،;.…]|\z)",
        // These answer as well: "the password is okay now". They are a pause only beside a comma, dots or a dash.
        Aside = @"(?:ok(?:ay)?|well|like|actually)(?=[\s,،;.…]|\z)", Rest = @"(?<![""'`\\\])])[^\S\n]*(?:[,،]|\.{2,}|…)",
        Close = @"[""'`\\\])]*";
    private const RegexOptions How = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex($@"{L}(?:{Strong}|(?<weak>{Weak})){R}{Thing}{Close}{Between}{{0,6}}?(?:['’]s{R}|{Gap}(?:is|are|was|equals|هو|هي|(?<to>to|الى|إلى)){R}|(?<its>{Rest}{Gap}it is|(?:{Rest})?{Gap}it['’]?s){R}|[^\S\n]*(?<sign>[:=]+>?|->|→))", How)]
    private static partial Regex Given();
    /// <summary>"PIN 4821", "the password for the wifi Tiger99": nothing says "is", so only what has a figure counts.</summary>
    [GeneratedRegex($@"{L}(?:{Strong}{R}{Thing}{Close}{Between}{{0,4}}?|{Weak}{R}{Thing})(?:{Rest})?{Gap}(?:(?:{Um}|{Aside})[,،]?{Gap})?(?=\S*\d|{Number})", How)]
    private static partial Regex Beside();
    /// <summary>"Tiger99 is my password", "use Tiger99 as my password".</summary>
    [GeneratedRegex($@"(?<v>(?:{Number}[\s,-]*){{3,}}|""[^""\n]+""|[^\s""]+)[^\S\n]*(?<={L}|[^\p{{L}}]|\s)(?:is|was|هو|هي|(?<as>as)){Gap}(?:(?<my>my|our){Gap}|(?:the|his|her|their|your){Gap})?(?<far>[\w'’-]+{Gap}){{0,3}}?(?:{Strong}|{Weak}){R}{Thing}", How)]
    private static partial Regex Turned();
    [GeneratedRegex(@"(?<!\p{L})(?:chang|set|reset|updat|mak|غير|خل)\p{L}*[^\n.?!]{0,60}$", How)]
    private static partial Regex Changes();
    [GeneratedRegex(@"(?<!\p{L})(?:use|set|put|take|make|keep|استخدم)[^\S\n]+$", How)]
    private static partial Regex Uses();
    /// <summary>What a pause leaves between "is" and the value.</summary>
    [GeneratedRegex($@"\G(?:(?<mark>[^\S\n]*[,،;]+|(?<!\s)[.:…]+|[^\S\n]+[.:…–—-]+(?=[^\S\n]))|[^\S\n]+{Um}|(?<=[,،;.:…–—-])[^\S\n]+{Aside}|(?<answer>[^\S\n]+{Aside})(?=[^\S\n]*(?:[,،;]|\.{{2,}}|…)|[^\S\n]+[–—-]+[^\S\n]))+", How)]
    private static partial Regex Pause();
    /// <summary>"Tell me what the password is, Onyx".</summary>
    [GeneratedRegex(@"(?<!\p{L})(?:what|where|which|how|whether|if|شنو|وين|ايش|شو)(?!\p{L})[^\n.?!]*$", How)]
    private static partial Regex Wonders();
    [GeneratedRegex("""\G["'”’).!?…]*[^\S\n]*(?:\n|\z)""", How)]
    private static partial Regex Ends();

    /// <summary>What needs no word in front of it.</summary>
    [GeneratedRegex("""
        -----BEGIN[ ][A-Z ]*PRIVATE[ ]KEY-----[\s\S]*?(?:-----END[ ][A-Z ]*PRIVATE[ ]KEY-----|\z)
        |(?<![\w-])(?:sk|pk|rk)[-_](?:[\w-]{16,})
        |(?<!\w)gh[pousr]_\w{20,}|(?<!\w)github_pat_\w{20,}|(?<![\w-])glpat-[\w-]{16,}|(?<!\w)hf_[A-Za-z0-9]{20,}|(?<!\w)npm_[A-Za-z0-9]{20,}
        |(?<!\w)(?:AKIA|ASIA)[0-9A-Z]{16}(?!\w)|(?<![\w-])AIza[\w-]{30,}|(?<![\w-])xox[abeoprs]-[\w-]{10,}|(?<!\w)sb(?:p|_publishable|_secret)?_[A-Za-z0-9_-]{20,}
        |(?<![\w-])eyJ[\w-]{10,}\.[\w-]{10,}(?:\.[\w-]*)?
        |(?<=(?<!\w)[Bb]earer[ ])[\w.~+/=-]{16,}|(?<=[Aa]uthorization:[ ]*[Bb]asic[ ])[\w+/=]{8,}
        |(?<=://[^\s/:@]{1,80}:)[^\s/@]{1,200}(?=@)
        |(?<=[?&](?:key|token|access_token|api_key|apikey|password|passwd|pwd|secret|sig|signature|auth)=)[^&\s"'#]{6,}
        """, RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex Keys();

    [GeneratedRegex(@"\G[^\S\n]*(?:(?:now|actually|just|simply|still|currently|probably|called|exactly|always|set to|changed to|صارت|الحين)[^\S\n]+){0,2}", How)]
    private static partial Regex Filler();
    [GeneratedRegex($@"\G(?:{Number}[\s,-]*){{3,}}", How)]
    private static partial Regex SaidNumber();
    [GeneratedRegex(@"\G\d(?:[ -]?\d){2,}(?![\w])", How)]
    private static partial Regex Figures();
    [GeneratedRegex("""\G[^\s"`<>“”«»,;]+""", How)]
    private static partial Regex Token();
    [GeneratedRegex(@"\G[^\S\n]*(?:characters?|chars?|letters?|digits?|numbers?|symbols?|words?|long|days?|weeks?|months?|years?|hours?|minutes?|seconds?|times?|tries|attempts?|حروف|ارقام|أرقام|خانات)(?!\p{L})", How)]
    private static partial Regex Unit();

    /// <summary>What comes after "the password is" when it tells something about the password.</summary>
    private static readonly HashSet<string> About = new(("""
        a an the my your his her our their its this that these those it he she they we you i in on at to for of from by as with without and or but so if unless until because than then
        wrong incorrect correct right invalid valid required needed necessary missing empty blank not never no yes too weak strong stronger safe secure insecure expired expiring expires old older new newer same different
        saved stored hidden shown visible typed entered asked sent kept changed reset forgotten lost written updated being going something anything nothing everything what who where when why how which there here
        ok okay fine good bad long short longer shorter case-sensitive optional unknown none null undefined true false enter show hide forgot forget type please must should can cannot can't could will would may might has have had do does did
        only also very really quite pretty private public protected encrypted accepted rejected denied refused set filled gone leaked compromised known shared ready important easy hard simple complicated complex
        below above inside under next minimum maximum min max least most between about all any both each some more less another other one copy paste change create confirm repeat verify login log sign signin submit cancel save remember
        generated managed handled checked tested read used reused stolen guessed cracked removed deleted cleared turned locked disabled enabled off up down out back
        غلط خطا خطأ صحيحة صحيحه صح غير مطلوبة مطلوبه نفس نفسها قديمة قديمه جديدة جديده ضعيفة ضعيفه قوية قويه في على علي من الى إلى مو مب مش ليست ليس فارغة فارغه محفوظة محفوظه منتهية منتهيه شنو وين ما لا
        """).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);

    /// <summary>The text without the secrets that are in it. It is the same object when there are none.</summary>
    /// <param name="key">A key that this app itself holds, whatever it looks like.</param>
    public static string Clean(string text, string? key = null, string mask = Mask)
    {
        var found = Find(text);
        if (key is { Length: >= 6 }) for (var i = text.IndexOf(key, StringComparison.Ordinal); i >= 0; i = text.IndexOf(key, i + key.Length, StringComparison.Ordinal)) found.Add((i, i + key.Length));
        if (found.Count == 0) return text;
        // The same value again, further on, where nothing announces it.
        foreach (var value in found.Select(f => text[f.From..f.To]).Where(v => v.Length >= 6).Distinct().ToList())
            for (var i = text.IndexOf(value, StringComparison.Ordinal); i >= 0; i = text.IndexOf(value, i + value.Length, StringComparison.Ordinal)) found.Add((i, i + value.Length));
        var (made, at) = (new StringBuilder(text.Length), 0);
        foreach (var (from, to) in found.OrderBy(f => f.From).ThenByDescending(f => f.To))
        {
            if (from >= at) made.Append(text, at, from - at).Append(mask);
            at = Math.Max(at, to);
        }
        return made.Append(text, at, text.Length - at).ToString();
    }

    /// <summary>There is a secret in it.</summary>
    public static bool Holds(string text) => Find(text).Count > 0;
    /// <summary>It carries the mark of a secret that was taken out: typed or sent, it would stand where the secret belongs.</summary>
    public static bool Masked(string text) => text.Contains(Mask, StringComparison.OrdinalIgnoreCase);

    private static List<(int From, int To)> Find(string text)
    {
        var found = new List<(int, int)>();
        foreach (Match m in Keys().Matches(text)) if (m.Length > 0) found.Add((m.Index, m.Index + m.Length));
        for (var m = Given().Match(text); m.Success;)
        {
            var end = m.Index + m.Length;
            var weak = m.Groups["weak"].Success || m.Groups["its"].Success || (m.Groups["to"].Success && !Changes().IsMatch(text[Math.Max(0, m.Index - 80)..m.Index]));
            var sign = m.Groups["sign"].Success;
            var pause = sign ? Match.Empty : Pause().Match(text, end);
            // "The password is okay, thanks" is answered already, so after that only what looks like a code is one.
            var value = Value(text, end + pause.Length, weak || pause.Groups["answer"].Success, sign);
            var marks = string.Concat(pause.Groups["mark"].Captures.Select(c => c.Value.Trim()));
            // "The password is, I think, wrong": after a pause a plain word is the value only when the sentence ends with it.
            if (value is { } p && marks.Length > 0 && !marks.Contains(':') && "\"'`“«".IndexOf(text[p.From - 1]) < 0
                && (marks == "." || !Ends().IsMatch(text, p.To) || Wonders().IsMatch(text[Math.Max(0, m.Index - 80)..m.Index]))) value = Value(text, end + pause.Length, true, false);
            if (value is { } v)
            {
                // In a web address the next name begins at the &.
                if (m.Index > 0 && text[m.Index - 1] is '?' or '&' && text.IndexOf('&', v.From, v.To - v.From) is > 0 and var cut) v.To = cut;
                found.Add(v); end = v.To;
            }
            m = Given().Match(text, end);
        }
        foreach (Match m in Beside().Matches(text)) if (Value(text, m.Index + m.Length, true, true, m.Value) is { } v) found.Add(v);
        foreach (Match m in Turned().Matches(text))
        {
            var v = m.Groups["v"];
            var said = v.Value.Trim('"', '\'', ' ', ',', '(', ')', ':');
            if (said.Length > 0 && (v.Value[0] == '"' || Shaped(said) || SaidNumber().IsMatch(said) || (m.Groups["my"].Success && !m.Groups["far"].Success && !Plain(said)
                && (!m.Groups["as"].Success || Uses().IsMatch(text[Math.Max(0, v.Index - 20)..v.Index])))))
                found.Add((v.Index + v.Value.IndexOf(said, StringComparison.Ordinal), v.Index + v.Value.IndexOf(said, StringComparison.Ordinal) + said.Length));
        }
        // What was taken out before, as in a retry, is no secret.
        found.RemoveAll(f => text.AsSpan(f.Item1, f.Item2 - f.Item1).Contains(Mask.AsSpan(1, Mask.Length - 2), StringComparison.Ordinal));
        return found;
    }

    /// <summary>It has a figure, and is as long as a code.</summary>
    private static bool Shaped(string s) => s.Length >= 4 && s.Any(char.IsDigit);
    private static bool Plain(string s) => About.Contains(s.Trim('.', '?', '!', ':', '\'', '(', ')', '[', ']', '*', '…'));

    /// <summary>The value that begins here, or null when what stands here is none.</summary>
    /// <param name="weak">The word before it has other meanings too, so only what looks like a code counts.</param>
    /// <param name="sign">A colon or nothing stands before it, and not a spoken "is": then it is one word.</param>
    private static (int From, int To)? Value(string text, int at, bool weak, bool sign, string? beside = null)
    {
        at += Filler().Match(text, at).Length;
        if (at < text.Length && text[at] == '\\') at++;
        if (at >= text.Length) return null;
        if ("\"'`“«".IndexOf(text[at]) is >= 0 and var q)
        {
            var close = text.IndexOfAny(["\"'`”»"[q], '\n'], ++at);
            if (close < 0) close = text.Length;
            var inside = text[at..close].TrimEnd('\\');
            if (inside.Trim().Length == 0 || char.IsWhiteSpace(inside[0]) || inside.All(c => c is '*' or '•' or '●' or '.')) return null;
            return (weak ? Shaped(inside) : !Plain(inside.Split(' ')[0]) || Shaped(inside)) ? (at, at + inside.Length) : null;
        }
        if (SaidNumber().Match(text, at) is { Success: true } spoken) return (at, at + spoken.Value.TrimEnd().Length);
        if (Figures().Match(text, at) is { Success: true } figures && (!weak || figures.Value.Count(char.IsDigit) >= 4))
            return Unit().IsMatch(text, at + figures.Length) || Year(figures.Value, beside) ? null : (at, at + figures.Length);
        if (!Token().Match(text, at).Success) return null;
        var value = Token().Match(text, at).Value.TrimEnd('.', '?', '!', ':', ')', ']', '}', '\'', '\\');
        if (value.Length == 0 || !value.Any(char.IsLetterOrDigit) || (value[0] == '[' && value[1..].All(char.IsLetter))) return null;
        if (weak) return Shaped(value) && !Year(value, beside) ? (at, at + value.Length) : null;
        if (value.All(char.IsDigit) && Unit().IsMatch(text, at + value.Length)) return null;
        var end = at + value.Length;
        if (Plain(value))
        {
            // "The password is the same as Tiger99": the words tell something, and still give it away.
            for (int n = 0, i = Next(text, end); n < 5 && i >= 0; n++)
            {
                var word = Token().Match(text, i).Value.TrimEnd('.', '?', '!', ')', '\'');
                if (word.Length >= 6 && word.Any(char.IsDigit) && word.All(c => char.IsLetterOrDigit(c) || "!@#$%^&*_-".Contains(c)) && (word.Any(char.IsLetter) || word.All(char.IsDigit))) return (i, i + word.Length);
                if (i + word.Length < text.Length && !char.IsWhiteSpace(text[i + word.Length])) break;
                i = Next(text, i + word.Length);
            }
            return null;
        }
        // Said aloud it can be several words: "blue horse seven".
        if (!sign && value.All(char.IsLetter))
            for (var (n, i) = (0, Next(text, end)); n < 5 && i >= 0; n++, i = Next(text, end))
            {
                var word = Token().Match(text, i).Value;
                if (About.Contains(word) || !char.IsLetterOrDigit(word[0])) break;
                end = i + word.TrimEnd('.', '?', '!', ':', ')').Length;
                if (end < i + word.Length) break;
            }
        return (at, end);
    }

    /// <summary>"The password for the report of 2026": a year, unless it stands right after the word.</summary>
    private static bool Year(string value, string? beside) => beside?.Trim().Contains(' ') == true && value.Length == 4 && (value.StartsWith("19", StringComparison.Ordinal) || value.StartsWith("20", StringComparison.Ordinal));

    /// <summary>Where the next word on this line begins, or -1.</summary>
    private static int Next(string text, int at)
    {
        if (at >= text.Length || text[at] is not (' ' or '\t')) return -1;
        while (at < text.Length && (text[at] is ' ' or '\t')) at++;
        return at < text.Length && Token().Match(text, at).Success ? at : -1;
    }
}
