using System.Globalization;
using System.Text.RegularExpressions;

namespace Onyx.Core;

public abstract partial record Step
{
    /// <summary>Something done to a file or a folder without the mouse.</summary>
    /// <param name="Do">One of <see cref="Verbs"/>.</param>
    /// <param name="Name">What the owner calls it, or its whole path.</param>
    /// <param name="As">The name of the zip.</param>
    public sealed record File(string Do, string Name, string As = "") : Step
    {
        /// <summary>"Bin" is the Recycle Bin, "erase" is for good, "give" goes to the dialog of an upload.</summary>
        public static readonly IReadOnlyList<string> Verbs = new[] { "find", "zip", "bin", "erase", "show", "give" };
    }

    /// <summary>Null for every line that is not one of these.</summary>
    private static File? Files(string verb, string rest) => !File.Verbs.Contains(verb) ? null
        : verb == "zip" && Pair(Slashed(rest)) is { Name.Length: > 0, Text: { } name } two ? new File(verb, two.Name, name)
        : Unquote(Slashed(rest)) is { } one && !string.IsNullOrWhiteSpace(one) ? new File(verb, Core.Text.TrimSpaces(one)) : null;

    /// <summary>The AI writes a path as it is, C:\new, and that \n is no new line.</summary>
    private static string Slashed(string rest) => Regex.Replace(rest, @"\\+(?!"")", @"\\", RegexOptions.CultureInvariant);
}

/// <summary>The places where Onyx may touch files. All of them are whole real paths.</summary>
/// <param name="Home">The user's own folder.</param>
/// <param name="Shelves">Desktop, documents and downloads, wherever they are.</param>
/// <param name="Drives">The roots of the drives, such as "D:\".</param>
/// <param name="Shut">Onyx's own folders, those it only reads, and the ones of Windows: nothing in them.</param>
/// <param name="Kept">Folders that stay themselves, such as the one of OneDrive. What lies in them is the owner's to delete.</param>
public sealed record Reach(string Home, IReadOnlyList<string> Shelves, IReadOnlyList<string> Drives, IReadOnlyList<string> Shut, IReadOnlyList<string> Kept)
{
    private static readonly HashSet<string> Rooms = new(StringComparer.OrdinalIgnoreCase)
    {
        "Desktop", "Documents", "Downloads", "Pictures", "Videos", "Music", "Contacts", "Favorites", "Links", "Saved Games", "Searches", "3D Objects", "OneDrive",
    };
    private static readonly HashSet<string> Windows = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows", "Windows.old", "Program Files", "Program Files (x86)", "Program Files (Arm)", "ProgramData", "Users", "Documents and Settings", "Recovery", "Boot", "EFI", "PerfLogs", "MSOCache", "Config.Msi",
        "System Volume Information", "$Recycle.Bin", "$WinREAgent", "$Windows.~BT", "$Windows.~WS", "WindowsApps", "OneDriveTemp", "inetpub",
    };

    private static string Bare(string path) => path.TrimEnd('\\');
    /// <summary>It is this folder, or lies in it.</summary>
    public static bool In(string path, string folder) => (Bare(path) + "\\").StartsWith(Bare(folder) + "\\", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Why this must not be zipped, moved or deleted, or null. Whatever is not plainly the owner's is refused: only what lies in the home
    /// folder or on a drive beside the folders of Windows, and no folder that holds a forbidden one.
    /// </summary>
    /// <param name="path">As Windows itself names it, after every link. The app layer compares that with what was asked for.</param>
    public string? Refuse(string path)
    {
        if (path.Length is 0 or > 1000 || !Regex.IsMatch(path, @"^[A-Za-z]:\\", RegexOptions.CultureInvariant) || path.IndexOfAny(new[] { '/', '*', '?', '"', '<', '>', '|', '%' }) >= 0 || path.Any(char.IsControl) || path.IndexOf(':', 2) >= 0) return "that is no plain path of this PC";
        var parts = path[3..].Split('\\');
        if (Bare(path).Length == 2) return "that is a whole drive";
        // Windows drops a dot or a blank at the end, and PROGRA~1 is another name for Program Files.
        if (parts.Any(p => p.Length == 0 || p[^1] is '.' or ' ' || Regex.IsMatch(p, @"~\d", RegexOptions.CultureInvariant))) return "that is no plain path of this PC";
        if (Closed(path) is { } no) return no;
        if (In(Home, path)) return "that holds your whole home folder";
        if (Shelves.Concat(Kept).FirstOrDefault(s => In(s, path)) is { } room) return $"that is or holds {room}, which stays";
        if (Shut.Any(s => In(s, path))) return "that holds a folder of Onyx or of Windows";
        if (In(path, Home)) return path[(Bare(Home).Length + 1)..] is var own && (Rooms.Contains(own) || own.StartsWith("OneDrive -", StringComparison.OrdinalIgnoreCase) && !own.Contains('\\')) ? "that is one of your main folders" : null;
        return Drives.Any(d => In(path, d)) ? null : "that is not on a drive of yours";
    }

    /// <summary>Why nothing in there is even looked at, or null.</summary>
    public string? Closed(string path)
    {
        if (Shut.Any(s => In(path, s))) return "that belongs to Onyx or to Windows, and I leave it alone";
        var top = (In(path, Home) ? Bare(path)[Bare(Home).Length..] : Bare(path)[2..]).TrimStart('\\').Split('\\')[0];
        if (top.Length == 0) return null;
        if (In(path, Home)) return top.Equals("AppData", StringComparison.OrdinalIgnoreCase) || top[0] == '.' || top.StartsWith("ntuser", StringComparison.OrdinalIgnoreCase) ? "programs keep their data there" : null;
        // The home folder lies in Users itself.
        return (Windows.Contains(top) || top[0] == '$') && !In(Home, path) ? "that belongs to Windows" : null;
    }
}

/// <summary>What the owner's words say about files. Nothing on a screen, no name of a file and no word of the AI counts here.</summary>
public static class Filing
{
    private static string Key(string s) => Router.Key(Text.Fold(s.Replace(" dot ", ".", StringComparison.OrdinalIgnoreCase)));

    private static readonly Regex Folder = Text.Rx(@"\b(?:folders?|director(?:y|ies))\b|مجلد|فولدر"), OneFile = Text.Rx(@"\bfiles?\b|ملف");
    /// <summary>"The test folder" is no file, and "the test file" no folder. Null: they do not say.</summary>
    public static bool? Folders(string words) => Key(words) is var k && Folder.IsMatch(k) == OneFile.IsMatch(k) ? null : Folder.IsMatch(k);

    // ---- what a sentence wants of a name -----------------------------------------------------------------------

    private const string Rid = @"(?:\b(?:delet\w+|remov\w+|eras\w+|trash\w*|discard\w*|clear\w*|empt\w+|wip\w+|rid|throw\w*)\b|(?<!\S)[وف]?[تين]?(?:ا?حذف|ا?مسح|ازل|شيل|فضي|فرغ)\S*)",
        Other = @"(?:(?<!\b(?:the|a|my|this|that|old|new|of) )\b(?:zip\w*|compress\w*|pack\w*|open\w*|show\w*|upload\w*|attach\w*|send\w*|cop(?:y|ying)|renam\w+|put\w*|mov(?:e|ing)|find\w*|email\w*|print\w*|shar(?:e|ing)|giv(?:e|ing)|creat\w+|mak(?:e|ing)|back(?:ing)? up)\b|(?<!\S)[وف]?(?:اضغط|افتح|ارفع|انسخ|انقل|ارسل|ارفق|حط)\S*)",
        No = @"\b(?:don t|do not|dont|doesn t|does not|didn t|never|not|shouldn t|should not|mustn t|must not|can t|cannot|won t|no longer)";
    /// <summary>
    /// What begins a part of a sentence that spares things. A verb of its own ends that part: "don't delete photos, delete test". In "wish" the end of the sentence can
    /// still want it gone ("I need test deleted"), and in "lack" it can spare it ("I don't want test deleted").
    /// </summary>
    private static readonly Regex Spare = Text.Rx(
        No + @"(?: (?:want|need|have|like|try|even|ever|really|actually|you|me|to|wanna|dare|think|believe|we|i|should|just|go|and|please|yet))* " + Rid + "(?<soft>)"
        + "|" + No + @"(?: to)? (?=" + Other + ")(?<none>)"
        + "|" + No + @"(?: (?:really|even|actually|ever|want|need|have|like|to|wanna|just))* (?<lack>need|want|us(?:e|ed|ing)|keep|leave|spare|like|care|require|miss|forget|mind|worry)\w*"
        + @"|\b(?<wish>needs?|wants?|needed|wanted)\b"
        + "|" + No + @"\b"
        + @"|\bbut\b|\b(?:except\w*|exclud\w+|other than|rather than|instead of|apart from|aside from|save|minus|barring|besides|without|spar(?:e|ing)|skip\w*|ignor\w+|preserv\w+|protect\w*|retain\w*|(?<soft>leav(?:e|ing)|keep\w*)|kept|us(?:e|ing)|hang on to|hold on to)\b"
        + @"|(?<!\S)و?لا (?!تنس)(?:ت\S+ )?[تين](?:حذف|مسح|زيل|شيل)\S*"
        + @"|(?<!\S)و?(?:ما|ماني|مو|لا) (?:عاد )?(?<lack>احتاج|محتاج|ابي|ابغي|اريد)\S*"
        + @"|(?<!\S)و?(?<wish>احتاج|محتاج|ابي|ابغي|اريد)\S*"
        + @"|(?<!\S)و?(?:الا|ما ?عدا|عدا|سوي|غير|باستثناء|بدون|مو|مب|مش|ليس|خل|خلي|خله|خلها|خليه|خليها|خلوا?|اترك\S*|ابق\S*|احتفظ\S*|احفظ\S*|لا \S+)(?!\S)");
    private static readonly Regex Ends = Text.Rx(Rid + "|" + Other),
        // What comes right after the name.
        Gone = Text.Rx(@"^(?: (?:folder|file|1|to|be|all|completely|permanently|مجلد|ملف))* (?:deleted|gone|removed|erased|trashed|wiped|binned|محذوف\S*|[تين]نحذف)\b"),
        Stays = Text.Rx(@"^(?: (?:folder|file|1))?(?:(?: (?:must|should|has|have|needs|to|can|will|is|just|also|be|still|very))* (?:stays?|staying|remains?|kept|left|important|safe|needed|in use)\b| (?:i|we) (?:still )?(?:need|want)(?: (?:it|that|this|them))?$| (?:not|no|keep|لا)$| لا [تي]\S+| (?:خله|خلها|خليه|خليها|[يت]بقي|ا?حتاجه|ا?حتاجها|ابيه|ابيها|مهم\S*|ضروري\S*|ما ?يصير|ما ?ينحذف)(?!\S))"),
        // "Keep it in the bin" and "don't delete it for good" spare nothing.
        Mild = Text.Rx(@"^(?: (?:folder|file|1))?(?: (?:in|into) (?:the |my )?(?:recycle )?(?:bin|trash)\b|(?: \w+)? (?:permanent(?:ly)?|for good|for ?ever)\b)"),
        // The thing itself, after a sentence that did something else with it: "and then delete the folder".
        Again = Text.Rx(@"\b(?:delet\w+|remov\w+|eras\w+|trash|discard|wipe|rid of)(?: (?:now|then|also|too|please|permanently|for|good|after|afterwards))*(?:$| (?:it|them|that|this|both)\b| (?:the |that |this |both )?(?:old |original )?(?:folders?|files?|originals?|source|1)(?! (?:in|called|named|with)\b))|(?<!\S)[وف]?(?:احذف|امسح|ازل)(?:ه|ها)?(?: (?:المجلد|الملف|الاصل)|$|(?<=ه|ها)(?!\S))"),
        Binned = Text.Rx(@"^(?: (?:folder|file|1|right|now|away|into|in|to|the|my|recycle))* (?:bin|trash)\b");
    private const string Its = @"(?: (?:the|my|that|this|a|old|whole|entire|folder|file|called|named|مجلد|ملف))*$";
    /// <summary>Right before a folder: something in it is meant. Before anything: another thing, that is like it or beside it.</summary>
    private static readonly Regex Inside = Text.Rx(@"(?:\b(?:in|inside|into|onto|within|from|under|out of|through|empty|clear(?: out)?|clean(?: up| out)?)|(?<!\S)(?:في|داخل|جوا|من|فضي|فرغ|نظف|بمجلد|بالمجلد))" + Its),
        Beside = Text.Rx(@"\b(?:(?<!rid |all |whole )of|with|containing|holding|like|than|near|next to|beside|around|before|outside|(?:shortcut|link|path) to)" + Its + @"|(?<!\S)(?:محتويات|ملفات|صور|نسخه|نسخ|اختصار|مثل|جنب|شبه)" + Its);

    private static bool Spares(string before, string after)
    {
        if (Stays.IsMatch(after)) return true;
        if (Spare.Matches(before).LastOrDefault() is not { } m || m.Groups["none"].Success || m.Groups["soft"].Success && Mild.IsMatch(after) || Ends.IsMatch(before[(m.Index + m.Length)..])) return false;
        return m.Groups["wish"].Success ? !Gone.IsMatch(after) : !m.Groups["lack"].Success || Gone.IsMatch(after);
    }

    /// <summary>Where the words say this name, whole: "clinic photos" is ClinicPhotos, "report two" is "report 2".</summary>
    private static (int From, int Count)? Where(IReadOnlyList<string> said, string name, int start = 0)
    {
        var want = Key(name).Replace(" ", "");
        if (want.Length == 0) return null;
        for (int i = start; i < said.Count; i++)
        {
            var run = "";
            for (int n = i; n < said.Count && run.Length < want.Length; n++)
            {
                run += said[n];
                // "و" is "and", and is written as part of the next word.
                if (run != want && !(run.Length > 1 && run[0] is 'و' or 'ل' or 'ب' && run[1..] == want)) continue;
                // A folder called "a" or "my" is meant only where it is called that.
                if (want.Length < 3 && !(i > 0 && said[i - 1] is "folder" or "file" or "called" or "named" or "zip" || want is not ("a" or "an" or "my") && n + 1 < said.Count && said[n + 1] is "folder" or "file")) continue;
                // "Test 2" is not Test.
                if (n + 1 < said.Count && said[n + 1].All(char.IsDigit)) continue;
                return (i, n - i + 1);
            }
        }
        return null;
    }

    /// <summary>What stands before and after each place where the words mean it. <paramref name="places"/>: also where they only say that something lies there.</summary>
    private static List<(string Before, string After)> Hits(string words, string name, bool folder, bool places = false)
    {
        var (said, hits) = (Text.Split(Key(words), ' ').ToList(), new List<(string, string)>());
        foreach (var n in Called(name, folder))
        {
            for (int from = 0; Where(said, n, from) is { } at; from = at.From + at.Count) Add(string.Join(' ', said.Take(at.From)), string.Concat(said.Skip(at.From + at.Count).Select(w => " " + w)));
            if (hits.Count > 0) break;
        }
        return hits;
        void Add(string before, string after) { if (places || !(folder && (Inside.IsMatch(before) || Regex.IsMatch(after, "^(?: folder)? s ", RegexOptions.CultureInvariant))) && !Beside.IsMatch(before)) hits.Add((before, after)); }
    }

    /// <summary>The names under which a file or folder can be meant: "report.pdf" and "report".</summary>
    private static IEnumerable<string> Called(string name, bool folder) => folder || Path.GetFileNameWithoutExtension(name) is not { Length: > 0 } bare || bare == name ? new[] { name } : new[] { name, bare };

    /// <summary>These words name it, and not only to spare it. Nearly the same is not the same: Maze is not Maiz.</summary>
    public static bool Names(string words, string name, bool folder) => Hits(words, name, folder).Any(h => !Spares(h.Before, h.After));
    /// <summary>They say this name, for whatever reason.</summary>
    public static bool Said(string words, string name, bool folder) => Hits(words, name, folder, places: true).Count > 0;
    /// <summary>The same words with <paramref name="name"/> cut out, so that a folder called "permanently" says nothing by its name.</summary>
    public static string Without(string words, string name, bool folder)
    {
        var said = Text.Split(Key(words), ' ').ToList();
        foreach (var n in Called(name, folder)) while (Where(said, n) is { } at) { said.RemoveRange(at.From, at.Count); said.Insert(at.From, "\u00a4"); }
        return string.Join(' ', said);
    }

    /// <summary>A name without spaces, marks and capitals.</summary>
    public static string Compact(string name) => Key(name).Replace(" ", "");

    /// <summary>What the AI asks for is this file or folder, whatever the spaces and capitals.</summary>
    public static bool Same(string asked, string name, bool folder) => Key(asked).Replace(" ", "") is { Length: > 0 } k && Called(name, folder).Any(n => Key(n).Replace(" ", "") == k);

    private static readonly Regex Pointed = Text.Rx(@"\b(?:it|that|this|them|same)\b|(?<!\S)و?(?:هذا|هذي|هذه|هذاك|هذيك|ذاك|نفسه|نفسها)(?!\S)|(?<!\S)و?(?:احذف|امسح|ازل|اضغط|ارفع|افتح)(?:ه|ها)(?!\S)");
    /// <summary>"Delete it", "that folder": what Onyx handled last.</summary>
    public static bool Points(string words) => Pointed.IsMatch(Key(words));

    private static readonly Regex Good = Text.Rx(@"\b(?:permanent(?:ly)?|for good|for ever|forever|irreversibly)\b|(?<!\S)(?:نهائيا?|للابد|بشكل دائم|ل?لابد)(?!\S)"),
        Held = Text.Rx(@"\b(?:not|don t|do not|never|without|no|isn t|instead of)(?: \w+){0,4} (?:permanent(?:ly)?|for good|for ever|forever|irreversibly)\b|\b(?:permanent(?:ly)?|for good|forever) (?:no|not)\b|(?<!\S)(?:لا|مو|بدون|مش)(?: \S+){0,4} (?:نهائيا?|للابد)");
    /// <summary>"Permanently", said as a wish or taken back. Null: neither.</summary>
    /// <param name="words">Without the name of what is to go (<see cref="Without"/>).</param>
    public static bool? Forever(string words) => Key(words) is var k && Good.IsMatch(k) ? !Held.IsMatch(k) : null;

    private static readonly Regex Bin = Text.Rx(@"\b(?:put|move|throw|send|drop)\b.*\b(?:recycle bin|bin|trash)\b"), Not = Text.Rx(@"\b(?:don t|do not|never|not)\b");
    /// <summary>The owner wants something gone: "delete", or "put it into the Recycle Bin".</summary>
    public static bool Rids(string words) => Asked.For(Act.Remove, new[] { words }) || Key(words) is var k && Bin.IsMatch(k) && !Not.IsMatch(k);

    /// <summary>The newest words about deleting want it. "No, don't delete it" ends an older wish.</summary>
    /// <param name="words">Newest first.</param>
    public static bool Wished(IReadOnlyList<string> words) => words.FirstOrDefault(w => Rids(w) || Asked.Refuses(Act.Remove, w)) is { } newest && Rids(newest);

    /// <summary>What "it" is in these words, as <see cref="Hits"/>.</summary>
    private static List<(string Before, string After)> Pointers(string words)
    {
        var k = Key(words);
        return Pointed.Matches(k).Select(m => (Before: k[..m.Index].TrimEnd(), After: k[(m.Index + m.Length)..])).Where(h => !Inside.IsMatch(h.Before) && !Beside.IsMatch(h.Before))
            // "But do it quietly" spares nothing, and "everything but it" does.
            .Select(h => Regex.IsMatch(h.Before, @"\b(?:every\w*|all|any\w*) (?:.* )?but$", RegexOptions.CultureInvariant) ? h : (h.Before.Replace(" but ", " "), h.After)).ToList();
    }

    /// <summary>
    /// The owner wants this one gone. The same sentence says so and names it, or points at what is known, or answers with the name. A newer sentence that spares it counts more.
    /// Whatever is not plain is a no, and then they are asked.
    /// </summary>
    /// <param name="words">Newest first.</param>
    /// <param name="known">It is what Onyx handled last for them.</param>
    /// <param name="answers">The newest words answer a question.</param>
    public static bool Dooms(IReadOnlyList<string> words, string name, bool folder, bool known, bool answers)
    {
        for (int i = 0; i < words.Count; i++)
        {
            var (w, hits, points) = (words[i], Hits(words[i], name, folder), Pointers(words[i]));
            if (hits.Concat(points).Any(h => Spares(h.Before, h.After))) return false;
            if (hits.Count > 0) return Rids(w) ? hits.Any(Removes) : i == 0 && answers && Answer(w, name, folder) && words.Any(Rids);
            if (Said(w, name, folder)) return false;
            if (Rids(w) && points.Count > 0 && (known || words.Skip(i + 1).Any(o => Names(o, name, folder)))) return true;
        }
        return false;
    }

    /// <summary>Words that come while this is about to go, and hold it back. "Keep the file b in the test folder" keeps the folder too.</summary>
    public static bool Keeps(string words, string name) => Hits(words, name, true, places: true) is var hits && hits.Concat(Pointers(words)).Any(h => Spares(h.Before, h.After)) || hits.Count == 0 && Asked.Refuses(Act.Remove, words) && !Rids(words);

    /// <summary>"Zip test and delete the photos" does not remove Test. "Zip test and delete it" does.</summary>
    private static bool Removes((string Before, string After) hit) => Ends.Matches(hit.Before).LastOrDefault() is not { } verb || Regex.IsMatch(verb.Value, "^" + Rid + "$", RegexOptions.CultureInvariant) || Again.IsMatch(hit.After) || Binned.IsMatch(hit.After);

    private static readonly HashSet<string> Answers = new("yes yeah no ok okay please i mean meant said it s is was the my that this a 1 folder file called named and with just only sorry actually نعم اي لا مجلد ملف المجلد الملف اللي هذا اقصد قصدي".Split(' '));
    /// <summary>Only the name, and perhaps where it is. "Open the photos folder" asks for something else.</summary>
    private static bool Answer(string words, string name, bool folder) => Without(words, name, folder).Split('\u00a4', 2) is [var before, var after] && Text.Split(before, ' ').Concat(Text.Split(after, ' ').TakeWhile(w => w is not ("in" or "on" or "from" or "at" or "في" or "علي" or "من"))).All(Answers.Contains);

    /// <summary>The whole breath is "do it". "Yes", "okay" and "go ahead" are said to anybody, and this cannot be undone.</summary>
    public static bool DoIt(string words) => Yes.IsMatch(Key(words));
    private static readonly Regex Yes = Text.Rx(@"^(?:(?:yes|yeah|ok|okay|please|now|and) )*do it(?: (?:now|please|onyx))*$|^(?:(?:نعم|اي|ايوه) )*(?:نفذ|نفذها|سوها|سويها)$");

    private static readonly Regex Sends = Text.Rx(@"\b(?:upload|attach|add|put|send|share|submit|post|give|import|insert)\b|(?<!\S)و?(?:ارفع|حمل|ارفق|ارسل|ضيف|حط)\S*");
    /// <summary>"Don't upload it", "stop the upload", "never give them the file". "Why don't you upload it" and "don't forget to attach it" want it.</summary>
    private static readonly Regex Off = Text.Rx(@"(?:(?<!\bwhy )\b(?:don t|do not|never|not to) (?!(?:forget|worry|wait|mind|stop|cancel)\b)(?:\S+ ){0,2}?|(?<!\bdon t |\bnot |\bnever )\b(?:stop|cancel) (?:(?:the|that|this) )?)"
        + @"(?:upload\w*|attach\w*|(?:send|share|give|sending|sharing|giving) (?:\S+ )?(?:it|that|this|them|(?:the |that |this )?file|\u00a4))(?!\S)"
        + @"|(?<!\S)و?لا (?:ترفع|ترفق|ترسله|ترسلها|تعطيه|تعطيها|تشاركه|تشاركها)\S*|(?<!\S)(?:وقف|اوقف|الغي|الغ) (?:ال)?رفع\S*"),
        On = Text.Rx(@"\b(?:upload|attach)\b|(?<!\S)و?(?:ارفع|ارفق)\S*");
    /// <summary>What they said since the request began holds the file back, and they did not ask for it again after that.</summary>
    public static bool Withheld(IReadOnlyList<string> said, string name) => said.Select(w => Without(w, name, false)).LastOrDefault(k => Off.IsMatch(k) || On.IsMatch(k)) is { } last && Off.IsMatch(last);

    private static readonly HashSet<string> Plain = new("google chrome microsoft edge firefox new tab home open file files folder folders the and with your from untitled my our a an it that this them page site website app window browser account form chat free upload uploads".Split(' '));
    /// <summary>The last place that the words send something to: "to my Drive", "in here". What follows is another wish.</summary>
    private static readonly Regex To = Text.Rx(@".*(?:\b(?:to|on|onto|in|into|at)\b|(?<!\S)(?:الي|علي|في|هنا)(?!\S)|(?<!\S)(?=لل)|\b(?=here\b))(.*?)(?=\b(?:and|then|please|now|so|can|could|for|as)\b|(?<!\S)(?:و\S+|بعدين)|$)");
    /// <summary>The words want a file given to a page or app with one of these titles: "upload it to my Drive" in "My Drive - Google Drive".</summary>
    /// <param name="words">Without the name of the file (<see cref="Without"/>). A page can choose its own title, so nothing but the place that they named counts.</param>
    public static bool Uploads(string words, string title)
    {
        var k = Key(words);
        if (!Sends.IsMatch(k) || Regex.IsMatch(k, @"\b(?:don t|do not|never|not) (?:\w+ )?(?:upload|attach|add|put|send|share|submit|post|give)\b", RegexOptions.CultureInvariant)) return false;
        if (To.Match(k) is not { Success: true } to) return false;
        var place = to.Groups[1].Value.Trim();
        if (place is "here" || to.Value.EndsWith("هنا", StringComparison.Ordinal) || Regex.IsMatch(place, @"^this (?:page|site|chat|form|email|mail)$", RegexOptions.CultureInvariant)) return true;
        var there = Text.Split(Key(title), ' ').ToHashSet();
        if (there.Overlaps(new[] { "gmail", "outlook", "mail", "inbox" })) there.UnionWith(new[] { "email", "mail", "gmail", "ايميل", "الايميل", "للايميل" });
        if (there.Contains("drive")) there.UnionWith(new[] { "درايف", "الدرايف", "للدرايف" });
        return Text.Split(place, ' ').Where(w => !Plain.Contains(w)).ToList() is { Count: > 0 } named && named.All(there.Contains);
    }

    private static readonly (Regex Said, string Name)[] Places =
    {
        (Text.Rx(@"\bdesktop\b|سطح المكتب"), "Desktop"), (Text.Rx(@"\bdocuments\b|المستندات"), "Documents"), (Text.Rx(@"\bdownloads\b|\bdownload folder\b|التنزيلات"), "Downloads"),
        (Text.Rx(@"\bpictures\b"), "Pictures"), (Text.Rx(@"\bvideos\b"), "Videos"), (Text.Rx(@"\bmusic\b"), "Music"),
    };
    private static readonly Regex Letter = Text.Rx(@"\b([a-z]) drive\b|\bdrive ([a-z])\b");

    /// <summary>
    /// Of several with one name the ones that lie where the words say: "on the desktop", "on the E drive", "in projects". When they name a main place and none lies
    /// there, none is meant.
    /// </summary>
    public static IReadOnlyList<string> There(IReadOnlyList<string> paths, string words)
    {
        if (paths.Count == 0) return paths;
        var name = Path.GetFileName(paths[0]);
        var k = Key(Without(words, name, true));
        static bool Holds(string path, string folder) => path.Split('\\').SkipLast(1).Contains(folder, StringComparer.OrdinalIgnoreCase);
        var main = Places.Where(p => p.Said.IsMatch(k)).Select(p => (Func<string, bool>)(path => Holds(path, p.Name)))
            .Concat(Letter.Matches(k).Select(m => m.Groups[1].Length + m.Groups[2].Length > 0 ? (m.Groups[1].Value + m.Groups[2].Value)[..1] : "").Select(l => (Func<string, bool>)(path => path.StartsWith(l + ":", StringComparison.OrdinalIgnoreCase)))).ToList();
        if (main.Count > 0) return paths.Where(p => main.Any(m => m(p))).ToList();
        if (paths.Count == 1) return paths;
        // The folders that all of them share tell nothing.
        var near = paths.Where(p => p.Split('\\').Skip(1).SkipLast(1).Any(f => !paths.All(o => Holds(o, f)) && Hits(k, f, true, places: true).Any(h => !Spares(h.Before, h.After)))).ToList();
        return near.Count > 0 ? near : paths;
    }

    /// <summary>The name of a zip as the owner said it, fit for a file. Null: nothing is left of it.</summary>
    public static string? Title(string name)
    {
        var clean = new string(Text.TrimSpaces(name).Where(c => !char.IsControl(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format && "\\/:*?\"<>|".IndexOf(c) < 0).ToArray());
        clean = Regex.Replace(clean, @"(?i)\.zip$", "", RegexOptions.CultureInvariant).Trim(' ', '.');
        return clean.Length is 0 or > 120 || Regex.IsMatch(clean, @"(?i)^(?:con|prn|aux|nul|com\d|lpt\d)(?:\.|$)", RegexOptions.CultureInvariant) ? null : clean;
    }

    /// <summary>"12 files, 3.4 MB".</summary>
    public static string Size(int files, long bytes, bool aloud = false)
    {
        var (n, unit, whole) = bytes switch { < 1000 => ((double)bytes, "bytes", "bytes"), < 999_500 => (bytes / 1e3, "KB", "kilobytes"), < 999_500_000 => (bytes / 1e6, "MB", "megabytes"), _ => (bytes / 1e9, "GB", "gigabytes") };
        return $"{files} file{(files == 1 ? "" : "s")}, {n.ToString(n < 10 && unit != "bytes" ? "0.#" : "0", CultureInfo.InvariantCulture)} {(aloud ? whole : unit)}";
    }

    /// <summary>Where it lies, in words: "Work in Documents".</summary>
    public static string Place(string path, string home)
    {
        var folder = Path.GetDirectoryName(path) ?? path;
        if (Reach.In(home, folder)) return "your home folder";
        var parts = (Reach.In(folder, home) ? folder[(home.TrimEnd('\\').Length + 1)..] : folder).TrimEnd('\\').Split('\\');
        return string.Join(" in ", parts.Reverse().Take(3).Select(p => p.EndsWith(':') ? "drive " + p[..1] : p));
    }

    /// <summary>The place of a path in words that can be heard: "drive C, Users, Sam, Desktop".</summary>
    public static string Aloud(string folder) => string.Join(", ", folder.Split('\\', StringSplitOptions.RemoveEmptyEntries).Select((p, i) => i == 0 ? "drive " + p.TrimEnd(':') : p));

    private static readonly Regex Opens = Text.Rx(@"(?i)\.(?:txt|md|pdf|docx|xlsx|pptx|csv|rtf|odt|ods|odp|jpe?g|png|gif|bmp|webp|heic|tiff?|mp3|wav|m4a|flac|ogg|mp4|mkv|mov|avi|webm|zip)$");
    /// <summary>A double click on it only shows it, and starts no program.</summary>
    public static bool Shows(string name) => Opens.IsMatch(name);

    private static readonly Regex Dialog = Text.Rx(@"^(?:delete|confirm)\b.*\b(?:files?|folders?|items?|shortcut)\b"), Empties = Text.Rx(@"(?<!\b(?:not|don t|never) )\b(?:empty|clear|clean)(?: (?:out|up|the|my|whole|all|of))* (?:recycle )?(?:bin|trash)\b|(?<!\S)(?:فضي|فرغ|افرغ|نظف)(?: كل)? (?:ال)?سله");
    /// <summary>
    /// What would delete for good by hand in File Explorer: Shift with Delete, "Empty Recycle Bin", and Yes in the question that Windows asks only then. The step erase
    /// is the one way, as it tells the owner first. Null: it is none of these.
    /// </summary>
    public static string? ByHand(Step step, string label, string bundle, string title, IReadOnlyList<string> words)
    {
        if (!bundle.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) return null;
        const string no = "This is not done by hand. Use bin \"NAME\", or erase \"NAME\" when the owner said for good.";
        if (step is Step.Key { Keys: var keys } && keys.Contains("shift") && keys[^1] is "forwarddelete" or "delete") return no;
        // Emptying the bin is a wish of its own, and it is all in there already.
        if (words.Any(w => Empties.IsMatch(Key(w)))) return null;
        var name = Key(label);
        return Regex.IsMatch(name, @"\bempty recycle bin\b|\bdelete permanently\b|\bpermanently delete\b", RegexOptions.CultureInvariant)
            || (Dialog.IsMatch(Key(title)) && (name is "yes" or "yes to all" || step is Step.Key { Keys: [.., "return" or "space" or "y"] })) ? no : null;
    }
}
