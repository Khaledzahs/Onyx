using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>What a media order does. Each says what must be true afterwards, so none is a switch: pausing what is paused does nothing.</summary>
public enum Play { Pause, Play, Next, Previous, Seek, Skip, Volume, VolumeBy, Mute, Unmute, Full, Window }

public abstract partial record Step
{
    /// <summary>An order for a player or for the sound of a program, from the owner's words (<see cref="Core.Media"/>). The AI has no such step.</summary>
    /// <param name="Amount">Seconds for <see cref="Play.Seek"/> and <see cref="Play.Skip"/>, percent for the volume.</param>
    /// <param name="On">"video", "music", "pc", the name of a site or program, "last" for what the order before this one was for, or "": not said.</param>
    /// <param name="Loose">The words can mean something else as well: "go to nine thirty-five".</param>
    /// <param name="Instead">The volume that was just changed was the wrong one. It goes back.</param>
    public sealed record Media(Play Do, double Amount = 0, string On = "", bool Loose = false, bool Instead = false) : Step
    {
        /// <summary>
        /// Beside a call or a sound, without the name, only what is plainly about media and makes nothing louder. A new volume is one of them only
        /// when it is lower than the old one, which the engine sees.
        /// </summary>
        public bool Calm => !Loose && (Do is Core.Play.Pause or Core.Play.Seek or Core.Play.Skip or Core.Play.Volume or Core.Play.Mute or Core.Play.Window or Core.Play.Next or Core.Play.Previous || (Do == Core.Play.VolumeBy && Amount < 0));
    }
}

public abstract record Clip : Local
{
    /// <summary>Plays the first result for these words on YouTube.</summary>
    public sealed record Find(string Words) : Clip;
    /// <summary>Opens a video that the page in front shows: the one at this place of the page, or, with 0, the only one whose title has all the words.</summary>
    public sealed record Open(int N, string Words) : Clip;
}

/// <summary>Something that Windows can control. Its title is app text: it is only compared, never followed and never logged.</summary>
/// <param name="App">Its program, as <see cref="Media.Program"/> writes it.</param>
/// <param name="At">Seconds from the start, now.</param>
/// <param name="End">0: it has none, such as a live stream.</param>
public sealed record Player(string App, string Title, bool Playing, double At = 0, double End = 0, bool Seeks = false, bool Next = false, bool Previous = false)
{
    /// <summary>The handle of whoever listed it, to order this very one.</summary>
    public object? Session { get; init; }
}

/// <summary>
/// Spoken orders for video, music and volume that need no AI, English and Arabic. Only whole sentences. What is not surely one of them is null
/// and goes to the AI.
/// </summary>
public static class Media
{
    // ---- which player --------------------------------------------------------------------------------------------

    /// <summary>What people call a program, and its file name without .exe.</summary>
    private static readonly Dictionary<string, string> Programs = new()
    {
        ["spotify"] = "spotify", ["chrome"] = "chrome", ["google chrome"] = "chrome", ["edge"] = "msedge", ["microsoft edge"] = "msedge", ["comet"] = "comet", ["brave"] = "brave", ["firefox"] = "firefox",
        ["opera"] = "opera", ["vivaldi"] = "vivaldi", ["vlc"] = "vlc", ["media player"] = "microsoft.media.player", ["apple music"] = "applemusic", ["itunes"] = "itunes", ["discord"] = "discord", ["steam"] = "steam",
    };
    private static readonly HashSet<string> Browsers = new() { "chrome", "msedge", "comet", "brave", "firefox", "opera", "vivaldi", "arc" }, Musical = new() { "spotify", "applemusic", "itunes", "tidal", "deezer", "musicbee", "foobar2000", "winamp" };
    /// <summary>Sites as the title of their tab ends.</summary>
    private static readonly string[] Pages = { "youtube music", "youtube", "netflix", "twitch", "vimeo", "soundcloud" };
    private static readonly KeyValuePair<string, string>[] Known = Programs.Keys.Concat(Pages).Where(n => !n.Contains(' ')).Select(n => KeyValuePair.Create(n, n)).ToArray();

    /// <summary>The program of a media session. Windows gives only the ID of the app: "MSEdge", "Spotify.exe" or "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify".</summary>
    public static string Program(string id)
    {
        var s = id.ToLowerInvariant();
        if (s.EndsWith(".exe", StringComparison.Ordinal)) return s[(s.LastIndexOfAny(new[] { '\\', '/' }) + 1)..^4];
        if (s.Contains("zunemusic", StringComparison.Ordinal)) return "microsoft.media.player";
        if (s.Contains("applemusic", StringComparison.Ordinal)) return "applemusic";
        // Firefox names itself with a number.
        if (s.StartsWith("308046b0af4a39cb", StringComparison.Ordinal) || s.StartsWith("6f193ccc56814779", StringComparison.Ordinal)) return "firefox";
        var bang = s.IndexOf('!');
        if (bang >= 0 && s[(bang + 1)..] is not "app" and var app) return app;
        // "MSEdge.Work.Default" is a profile.
        return (bang >= 0 ? s[..bang] : s).Split('.', '_')[0] is var first && first.StartsWith("opera", StringComparison.Ordinal) ? "opera" : first;
    }

    /// <summary>The same from the file name of a program.</summary>
    public static string Stem(string exe) => exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe[..^4].ToLowerInvariant() : exe.ToLowerInvariant();

    /// <summary>For the pill: "Edge volume 35%".</summary>
    public static string Named(string? app) => app switch { null => "PC", "vlc" => "VLC", "msedge" => "Edge", "microsoft.media.player" => "Media Player", "applemusic" => "Apple Music", "" => "", _ => char.ToUpperInvariant(app[0]) + app[1..] };

    /// <summary>The file name of the program the owner named. Null: a site, or none.</summary>
    public static string? App(string on) => Programs.GetValueOrDefault(on);

    /// <summary>The site of a browser window, by the end of its title: "Lo-fi mix - YouTube - Microsoft Edge".</summary>
    public static string? Site(string title) =>
        Regex.Match(title.ToLowerInvariant(), @"(?:^|[-–—|•·] )(youtube music|youtube|netflix|twitch|vimeo|soundcloud|spotify|reddit|github|wikipedia|google search|instagram|tiktok|linkedin)(?= [-–—|] [^-–—|]+(?: [-–—|] [^-–—|]+)?$|$)", RegexOptions.CultureInvariant | RegexOptions.RightToLeft)
            is { Success: true } m ? (m.Groups[1].Value == "google search" ? "google" : m.Groups[1].Value) : null;

    /// <summary>This window shows what the player plays. A browser has one player for all of its tabs, so the title of the tab has to be that of the video.</summary>
    private static bool Shows((string App, string Title) window, Player p) =>
        window.App == p.App && (!Browsers.Contains(p.App) || (p.Title.Trim().Length > 0 && Regex.IsMatch(window.Title, @"(?<![\p{L}\p{N}])" + Regex.Escape(p.Title.Trim()) + @"(?![\p{L}\p{N}])", RegexOptions.CultureInvariant)));

    /// <summary>
    /// The player an order is for: the one that is named, else the one in the owner's window, else the one of the last order, else the only one
    /// that it can mean. Null: there is a doubt, and the AI decides.
    /// </summary>
    /// <param name="front">The owner's window.</param>
    /// <param name="windows">All open windows, and the tabs that could be read.</param>
    /// <param name="last">The program of the last order.</param>
    public static Player? Choose(Step.Media m, IReadOnlyList<Player> all, (string App, string Title) front, IReadOnlyList<(string App, string Title)> windows, string? last)
    {
        static Player? Only(IEnumerable<Player> some) => some.Take(2).ToList() is [var one] ? one : null;
        bool Can(Player p) => m.Do switch { Play.Play => !p.Playing, Play.Next => p.Next, Play.Previous => p.Previous, _ => p.Playing };
        var some = m.On switch
        {
            "video" => all.Where(p => !Musical.Contains(p.App)).ToList(),
            "music" when all.Any(p => Musical.Contains(p.App)) => all.Where(p => Musical.Contains(p.App)).ToList(),
            "" or "last" or "music" => all,
            _ when App(m.On) is { } app => all.Where(p => p.App == app).ToList(),
            _ => all.Where(p => Browsers.Contains(p.App) && windows.Any(w => Shows(w, p) && Site(w.Title) == m.On)).ToList(),
        };
        if (m.On is not ("" or "last" or "video" or "music")) return Only(some.Where(Can)) ?? Only(some);
        var (mine, prior) = (Only(some.Where(p => Shows(front, p))), Only(some.Where(p => p.App == last)));
        var first = m.On == "last" ? prior ?? mine : mine ?? prior;
        // "Play some music" is not the film that somebody paused.
        if (m.Loose && m.Do is Play.Seek or Play.Skip || (m.Do == Play.Play && m.On == "music" && !some.Any(p => Musical.Contains(p.App)))) return first;
        if (first is not null && (Can(first) || m.Do is not (Play.Pause or Play.Next or Play.Previous))) return first;
        if (m.Do == Play.Play && some.Any(p => p.Playing)) return null;
        var able = some.Where(Can).ToList();
        return able.Count > 0 ? Only(able) : first ?? Only(some);
    }

    // ---- the words -----------------------------------------------------------------------------------------------

    private static string Alt(IEnumerable<string> names) => string.Join("|", names.OrderByDescending(n => n.Length));
    private static readonly string Names_ = Alt(Programs.Keys.Concat(Pages)),
        Kind = "(?:(?:the|this|that|my|your|some) )?(?:(?<video>video|movie|film|clip|show|episode|stream|الفيديو|فيديو|المقطع|الفيلم|الفلم|الحلقه|المسلسل)|(?<music>music|songs?|track|playlist|album|podcast|الموسيقي|موسيقي|الاغنيه|اغنيه|الاغاني|اغاني|الميوزك|ميوزك))",
        Thing = $"(?:{Kind}|(?:the )?(?<name>{Names_})(?: (?:app|tab|window|video))?)",
        What = $"(?:{Thing}|(?<pc>(?:(?:the|my) )?(?:pc|computer|laptop|system|windows)|الكمبيوتر|الجهاز|اللابتوب|الويندوز))",
        Unit = "(?:hours?|hrs?|minutes?|mins?|seconds?|secs?)", Time = $"(?<t>\\d+ {Unit}(?:(?: and)? \\d+(?: {Unit})?)*)",
        Little = "(?:just )?(?:a|some) (?:(?:tiny |little )?bit|little|tad)(?: more)?|slightly|(?:كمان )?(?:شويه?|شوي شوي|قليلا)(?: كمان)?", Lot = "a lot|way|much|كثير|كتير|وايد",
        Much = $"(?:(?<little>{Little})|(?<lot>{Lot})|by (?<by>\\d{{1,3}})(?: percent)?|more)",
        Level = "(?:(?<n>\\d{1,3})(?: percent)?|(?:the )?(?<max>max(?:imum)?|full|الاخر)|(?<half>half|النص|نص))",
        Set = "(?:set|put|make|turn|change|bring|get|lower|raise|increase|decrease|reduce|drop|keep|crank)(?: (?:up|down))?", Sound = "(?:the )?(?:volume|sound)(?: level)?", Of = $"(?: (?:of|on|for|in|from) {What})?",
        ArSet = "(?:خلي|خل|حط|سوي|اجعل|عدل|غير|ارفع|نزل|علي|وطي|قصر|اخفض|زيد)(?:ه|ها)?", ArUp = "(?:علي|علو|ارفع|زيد|زود|كبر)", ArDown = "(?:وطي|قصر|نزل|اخفض|خفض|قلل|نقص)", ArSound = "(?:ال)?صوت", ArTo = "(?: (?:علي|الي|ل|عند|ب|في))?",
        Go = "(?:go|get|skip|jump|move|seek|rewind|(?:fast )?forward|take|bring|play|start|scrub)", Along = $"(?: (?:back|forwards?|ahead|me|it|{Thing}))*", ArGo = "(?:روح|اروح|انتقل|اذهب|قدم|رجع|ارجع|وديني|وديه|حط|حطه|خليه|شغله?)";

    private static readonly (Regex Said, Func<Match, Step.Media?, Step.Media?> Order)[] Orders = new (string, Func<Match, Step.Media?, Step.Media?>)[]
    {
        // ---- pause and play. "Stop it" is Onyx's own.
        // To start, restart or سكر a program is to open or close it. Only a video or music is meant otherwise.
        ($"(?:pause|stop|stop playing|hold|بوز|وقف|اوقف|وقفلي) {Thing}|سكر {Kind}|stop {Thing} (?:from )?playing", (m, _) => new(Play.Pause, On: On(m))),
        ($"(?:pause|بوز)(?: (?:it|this|that|again))*|stop playing(?: it)?|(?:it|this|that|{Thing})(?: s| is)? (?:still )?(?:not paused|not stopped|still (?:playing|running|going))|بوزه|ما وقف|لسا(?:ه|ته)? شغال", (m, last) => new(Play.Pause, On: Or(m, last), Loose: true)),
        ($"(?:resume|unpause|play|continue|continue playing|keep playing|start playing|كمل|استمر) {Thing}|(?:start|شغل) {Kind}", (m, _) => new(Play.Play, On: On(m))),
        ("(?:resume|unpause|play|continue playing|keep playing)(?: (?:it|this|that|again))*|كمله|شغله", (m, last) => new(Play.Play, On: Or(m, last), Loose: true)),
        ("(?:(?:(?:go|skip) to |play )?(?:the )?next|skip(?: this| the| that)?) (?:(?<music>song|track)|(?<video>video|episode|clip))|(?:شغل |روح )?(?:(?<music>الاغنيه)|(?<video>الفيديو|الحلقه|المقطع)) (?:اللي بعده?ا?|الجايه?|الجاي|التاليه?|القادمه?)", (m, _) => new(Play.Next, On: On(m))),
        ("(?:(?:go (?:back )?to |play )?(?:the )?previous) (?:(?<music>song|track)|(?<video>video|episode|clip))|(?:شغل |ارجع |رجع )?(?:(?<music>الاغنيه)|(?<video>الفيديو|الحلقه|المقطع)) (?:اللي قبله?ا?|السابقه?)", (m, _) => new(Play.Previous, On: On(m))),

        // ---- to a time. "Nine thirty-five" can also be a time of day.
        ($"(?:{Go}{Along} )?(?:to|at|from) (?:the )?(?:minutes? (?<min>\\d+)(?:(?: and)? (?<sec>\\d{{1,2}})(?: seconds?)?)?|seconds? (?<sec>\\d+)|{Time}(?: marks?)?)|{ArGo}(?: {Kind})?{ArTo} (?:minutes? (?<min>\\d+)(?:(?: and)? (?<sec>\\d{{1,2}})(?: seconds?)?)?)", (m, _) => At(m) is { } at ? new(Play.Seek, at, On(m)) : null),
        ($"{Go}{Along} (?:to|at|from) (?<c>\\d+ [0-5]?\\d(?: [0-5]?\\d)?)|{ArGo} (?:علي|الي|ل) (?<c>\\d+ [0-5]?\\d(?: [0-5]?\\d)?)", (m, _) => new(Play.Seek, m.Groups["c"].Value.Split(' ').Aggregate(0.0, (all, n) => all * 60 + int.Parse(n)), On(m), On(m).Length == 0)),
        ($"restart {Kind}|replay {Thing}|(?:start|play) {Thing} (?:over|again|from the (?:beginning|start|top))|{Go}{Along} to the (?:beginning|start) of {Kind}|(?:رجع|عيد) {Kind} (?:من (?:الاول|البدايه)|للبدايه|للاول)", (m, _) => new(Play.Seek, 0, On(m))),

        // ---- by a time
        ($"(?:(?:go|skip|jump|move|seek|take|bring)(?: (?:me|it|{Thing}))? )?(?:back|backwards?|rewind)(?: (?:me|it|{Thing}))?(?: by)? {Time}(?: back)?|(?:go|skip|jump|move) {Time} back(?:wards?)?|(?:رجع|ارجع|رجعي|رجعه|رد)(?: {Kind})?(?: (?:لورا|ورا|للخلف|للوراء))?(?: {Time})(?: (?:لورا|ورا|للخلف|للوراء))?", (m, _) => new(Play.Skip, -Seconds(m), On(m))),
        ($"(?:skip|jump|(?:fast )?forward|advance)(?: (?:it|{Thing}))?(?: (?:ahead|forwards?))?(?: by)? {Time}(?: (?:ahead|forwards?|more))?|(?:go|move|seek)(?: (?:it|{Thing}))? (?:ahead|forwards?)(?: by)? {Time}|(?:go|move) {Time} (?:ahead|forwards?)|(?:قدم|قدمي|قدمه|اقفز|طوف|سكب|تخطي|عدي)(?: {Kind})?(?: (?:لقدام|قدام|للامام))?(?: {Time})(?: (?:لقدام|قدام|للامام))?", (m, _) => new(Play.Skip, Seconds(m), On(m))),
        ($"rewind(?: (?:it|{Thing}))?(?: (?:{Little}))?|رجع {Kind} (?:شويه?)(?: (?:لورا|ورا))?", (m, _) => new(Play.Skip, -10, On(m))),
        ($"(?:skip|jump) (?:ahead|forward)(?: (?:{Little}))?|fast forward(?: (?:it|{Thing}))?(?: (?:{Little}))?|قدم {Kind} شويه?", (m, _) => new(Play.Skip, 10, On(m))),
        ($"(?:(?:skip|go|jump) )?(?:another|كمان) {Time}|{Time} (?:more|again|كمان)", (m, last) => last is { Do: Play.Skip } ? new(Play.Skip, Seconds(m) * Math.Sign(last.Amount), "last") : null),
        ("more|again|(?:1|once) more(?: time)?|do (?:it|that) again|كمان|كمان مره|مره ثانيه", (_, last) => last is { Do: Play.Skip or Play.VolumeBy } ? last with { On = "last", Loose = true, Instead = false } : null),

        // ---- a volume in percent
        ($"(?:{Set} )?{Sound}{Of}(?: (?:up|down))?(?: (?:to|at|on|2|is))? {Level}|{Set} {What}(?: s)? (?:volume|sound)(?: (?:to|at|on))? {Level}|{What}(?: s)? (?:volume|sound)(?: (?:to|at|on))? {Level}|(?:{ArSet} )?{ArSound}(?: {What})?{ArTo} {Level}", (m, last) => To(m, On(m) is { Length: > 0 } on ? on : Loud(last) ? "last" : "pc")),
        ($"{Set} {What}(?: (?:to|at|on))? {Level}(?: (?:of |in )?(?<word>volume|sound))?|{ArSet} {What}{ArTo} {Level}", (m, last) => m.Groups["word"].Success || (Loud(last) && m.Groups["n"].Success) ? To(m, On(m)) : null),
        ($"(?:(?:{Set}|{ArSet}|try|no) )?(?:(?:it|that|this) )?(?:(?:to|at|like|علي|الي|ل) )?{Level}(?: volume)?", (m, last) => Loud(last) && To(m, "last") is { } to ? to with { Loose = true } : null),
        // "Turn up the volume." "Volume of the video."
        ($"(?:(?:no|not that|i mean|i meant) )*(?:{Sound} (?:of|on|for|in|from) {What}|(?:the )?{What}(?: s)? volume|{ArSound} {What})(?: (?:instead|i mean|not the (?:pc|computer)|مو الكمبيوتر))?", (m, last) => Loud(last) ? last! with { On = On(m), Loose = true, Instead = true } : null),

        // ---- louder and quieter. Without a target it is the volume of the PC, and "louder" that of the last order.
        ($"(?:turn|crank|bring|put) (?<up>up|down) {Sound}{Of}(?: {Much})?|(?:turn|crank|bring|put) {Sound}{Of} (?<up>up|down)(?: {Much})?|{Sound}{Of} (?<up>up|down)(?: {Much})?|(?<up>raise|increase|lower|decrease|reduce) {Sound}{Of}(?: {Much})?", (m, _) => By(m, On(m))),
        ($"(?:turn|crank|bring) {Thing} (?<up>up|down)(?: {Much})?|(?:turn|crank|bring) (?<up>up|down) {Thing}(?: {Much})?|make {Thing} (?:{Much} )?(?<up>louder|quieter|softer)(?: {Much})?", (m, _) => By(m, On(m))),
        ($"(?:{Much} )?(?<up>louder|quieter|softer)(?: {Much})?|make (?:it|the (?:volume|sound)) (?:{Much} )?(?<up>louder|quieter|softer|higher|lower)(?: {Much})?", (m, last) => By(m, Loud(last) ? "last" : "")),
        ($"(?:turn|bring|crank) (?:it|that) (?<up>up|down)(?: {Much})?|(?:{Much} )?(?<up>up|down|higher|lower|less)(?: {Much})?|(?:still )?too (?<up>loud|quiet|low|high)|{Much}|(?<up>اكثر|زيد|زيده|اعلي|كمان|زياده|اقل|وطيه|نزله|قصره)(?: {Much})?", (m, last) => Loud(last) ? By(m, "last", last) with { Loose = true } : null),
        ($"(?:مره )?(?<up>{ArUp}|{ArDown}) (?:علي )?{ArSound}(?: {What})?(?: {Much})?", (m, _) => By(m, On(m))),

        // ---- mute. "Unmute" alone is the microphone of a call.
        ($"mute(?: (?:the )?(?:sound|volume)(?: (?:of|on|for) {What})?| {What})?|(?:the )?sound off|turn (?:off the sound|the sound off)|(?:اكتم|سكت) (?:{ArSound}(?: {What})?|{What})", (m, _) => new(Play.Mute, On: On(m))),
        ($"unmute (?:(?:the )?(?:sound|volume)(?: (?:of|on|for) {What})?|{What})|(?:the )?sound on|turn (?:on the sound|the sound (?:back )?on)", (m, _) => new(Play.Unmute, On: On(m))),

        // ---- full screen
        ($"(?:exit|leave|close|quit|end|stop|get out of|turn off)(?: the)? full ?screen(?: mode)?|make (?:the )?(?:screen|{Kind}) (?:small|smaller|normal)(?: again)?|full ?screen off|not full ?screen|(?:صغر|صغري) الشاشه|(?:اطلع|اخرج|طلع) من (?:ملء الشاشه|الشاشه الكامله|(?:ال)?ف[لو]ل? سكرين)", (_, _) => new(Play.Window)),
        ($"(?:(?:make|put|turn|open|get)(?: (?:it|this|that|{Thing}|the screen|screen))?(?: (?:to|in|into|on))? |(?:go|enter|go to|go into) )?full ?screen(?: (?:mode|on|{Kind}))?|make (?:the )?(?:screen|{Kind}) (?:big|bigger|large|larger|full)|(?:كبر|كبري) (?:الشاشه|{Kind})|(?:(?:خلي|حط|سوي|افتح)(?:ه|ها)? )?(?:(?:الشاشه|{Kind}) )?(?:علي )?(?:ملء الشاشه|شاشه كامله|الشاشه كامله|ف[لو]ل? سكرين)", (_, _) => new(Play.Full)),
    }.Select(o => (Core.Text.Rx($"^(?:{o.Item1})$"), o.Item2)).ToArray();

    private static readonly Regex Suffix = Core.Text.Rx($"^(?<rest>.+?) (?:on|in|from|at|علي|في|ع|من) {What}$"), Lead = Core.Text.Rx("^" + OpenTalk.Kindly), Joint = Core.Text.Rx(@"\s*(?:[,;،.]|\b(?:and|then)\b)+\s*(?:(?:and|then)\s+)*|\s+(?:و|ثم|بعدين)\s+|\s+و(?=\p{L}{3})");

    private static readonly Regex Moved = Core.Text.Rx("^(?:(?:go|move|take|bring|seek) it|قدمه|رجعه) ");

    private static bool Loud(Step.Media? last) => last is { Do: Play.Volume or Play.VolumeBy };
    private static string On(Match m) => m.Groups["name"] is { Success: true } n ? n.Value : m.Groups["pc"].Success ? "pc" : m.Groups["video"].Success ? "video" : m.Groups["music"].Success ? "music" : "";
    private static string Or(Match m, Step.Media? last) => On(m) is { Length: > 0 } on ? on : last is not null ? "last" : "";
    private static double Seconds(Match m) => Seconds(m.Groups["t"].Value);
    private static double? At(Match m) => m.Groups["t"].Success ? Seconds(m) : (m.Groups["min"].Success ? int.Parse(m.Groups["min"].Value) * 60.0 : 0) + (m.Groups["sec"].Success ? int.Parse(m.Groups["sec"].Value) : 0) is var at && at < 86400 ? at : null;

    private static Step.Media? To(Match m, string on) => (m.Groups["max"].Success ? 100 : m.Groups["half"].Success ? 50 : int.Parse(m.Groups["n"].Value)) is var n and <= 100 ? new(Play.Volume, n, on) : null;

    /// <summary>How far one order goes when the owner does not say it, in percent.</summary>
    public const double Plain = 10, Bit = 5, Far = 25;

    private static Step.Media By(Match m, string on, Step.Media? last = null)
    {
        var up = m.Groups["up"].Value;
        var much = m.Groups["by"].Success ? double.Parse(m.Groups["by"].Value) : m.Groups["little"].Success ? Bit : m.Groups["lot"].Success ? Far : Plain;
        // "A little more" goes on where the last one went.
        var down = up.Length == 0 ? last is { Do: Play.VolumeBy, Amount: < 0 } : up is "down" or "lower" or "decrease" or "reduce" or "quieter" or "softer" or "less" or "loud" or "high" or "اقل" or "وطيه" or "نزله" or "قصره" || Regex.IsMatch(up, "^" + ArDown + "$");
        // The keys of the PC go by steps of their own. A number is exact.
        return new(Play.VolumeBy, down ? -much : much, on.Length == 0 && m.Groups["by"].Success ? "pc" : on);
    }

    /// <summary>"1 hours 10 minutes 5": a number without its unit is of the next smaller one.</summary>
    private static double Seconds(string time)
    {
        var (all, unit) = (0.0, 3600);
        foreach (Match m in Regex.Matches(time, @"(\d+)(?: ([hms]))?"))
        {
            unit = m.Groups[2].Value switch { "h" => 3600, "m" => 60, "s" => 1, _ => Math.Max(1, unit / 60) };
            all += double.Parse(m.Groups[1].Value) * unit;
        }
        return all;
    }

    /// <summary>The orders in these words. Null when they are not plainly for a player, the volume or a video.</summary>
    /// <param name="last">The last media order, if it was a moment ago.</param>
    /// <param name="site">The site in front (<see cref="Site"/>).</param>
    /// <param name="site">The site in front (<see cref="Site"/>). It is asked only for words that need it: every look at the window before the request begins is time in which a click takes the request along.</param>
    public static Local? Match(string raw, Step.Media? last = null, Func<string?>? site = null)
    {
        if (Watch(raw, site) is { } clip) return clip;
        var text = Router.Clean(raw);
        return Text.Split(text, ' ').Count > 24 ? null : All(text, last) is { } all ? new Local.Steps(all) : null;
    }

    /// <summary>"Pause, go back a minute." Every part has to be an order.</summary>
    private static List<Step>? All(string text, Step.Media? last)
    {
        if (Single(text, last) is { } one) return new() { one };
        foreach (Match cut in Joint.Matches(text))
        {
            var (left, right) = (text[..cut.Index], text[(cut.Index + cut.Length)..]);
            if (left.Length == 0 || right.Length == 0) continue;
            // "Go to Spotify and play some music."
            if (Said(left) is var to && Regex.Match(to, "^(?:go to|open|launch|switch to|start|افتح|روح|روح علي|اوبن) (?:the )?(spotify|apple music)$") is { Success: true } app && Regex.IsMatch(Said(right), "^(?:play|start|شغل)(?: (?:some|my|the|لي))* (?:music|songs?|something|موسيقي|اغاني|اغنيه|ميوزك)$"))
                return new() { new Step.Open(app.Groups[1].Value), new Step.Media(Play.Play, On: app.Groups[1].Value) };
            if (Single(left, last) is { } first && All(right, first) is { } rest) return rest.Prepend(first).ToList();
        }
        return null;
    }

    private static Step.Media? Single(string text, Step.Media? last)
    {
        var said = Said(text);
        // "Move it to eleven thirty" and "move it back an hour" can be an appointment. Only right after a media order they are the film.
        if (Order(said, last) is { } whole) return last is null && (whole is { Do: Play.Seek, Loose: true } || (whole is { Do: Play.Skip, On: "", Amount: >= 60 or <= -60 } && Moved.IsMatch(said))) ? null : whole;
        return Suffix.Match(said) is { Success: true } on && Order(on.Groups["rest"].Value, last) is { Instead: false } order ? order with { On = On(on), Loose = false } : null;
    }

    private static Step.Media? Order(string said, Step.Media? last)
    {
        foreach (var (words, order) in Orders)
            if (words.Match(said) is { Success: true } m && order(m, last) is { } found) return found;
        return null;
    }

    // ---- numbers ---------------------------------------------------------------------------------------------------

    private static readonly Dictionary<string, int> Counts = new[]
    {
        "zero", "one واحد وحده", "two اثنين ثنين اتنين", "three ثلاث ثلاثه تلات تلاته", "four اربع اربعه", "five خمس خمسه", "six ست سته", "seven سبع سبعه", "eight ثمان ثماني ثمانيه تمانيه تمنيه", "nine تسع تسعه", "ten عشر عشره",
        "eleven احدعش احداعش", "twelve اثنعش اطنعش", "thirteen ثلطعش تلتعش", "fourteen اربعطعش اربعتعش", "fifteen خمسطعش خمستعش", "sixteen ستطعش ستعش", "seventeen سبعطعش سبعتعش", "eighteen ثمنطعش تمنتعش", "nineteen تسعطعش تسعتعش",
        "twenty عشرين", "thirty ثلاثين تلاتين", "forty fourty اربعين", "fifty خمسين", "sixty ستين", "seventy سبعين", "eighty ثمانين تمانين", "ninety تسعين", "hundred ميه مئه",
    }.SelectMany((words, i) => words.Split(' ').Select(w => (w, N: i <= 20 ? i : (i - 18) * 10))).ToDictionary(p => p.w, p => p.N);

    /// <summary>The words as the orders above are written: lower case, no marks, Arabic spelled one way, numbers as digits, units and the names of programs in English.</summary>
    internal static string Said(string text)
    {
        var s = Text.Fold(text.ToLowerInvariant()).Replace("%", " percent ").Replace("٪", " percent ");
        s = OpenTalk.Key(Regex.Replace(s, "[٠-٩]", m => ((char)(m.Value[0] - '٠' + '0')).ToString()));
        s = Regex.Replace(s, @"\b(?:في الميه|بالميه|بالمئه|في المئه|per cent)", "percent");
        s = Regex.Replace(s, @"(?<=[\u0620-\u064A])(?=\d)|(?<=\d)(?=[\u0620-\u064A])", " ");
        s = Lead.Replace(s, "");
        s = Regex.Replace(s, @"(?<=\S )?(?: (?:please|now|for me|real quick|right now|لو سمحت|من فضلك|الحين|الان))+$", "");
        s = Numbers(s);
        s = Regex.Replace(s, @"(?<!\S)(?:(?<m>دقيقتين)|(?<s>ثانيتين)|ساعتين)(?!\S)", m => m.Groups["m"].Success ? "2 minutes" : m.Groups["s"].Success ? "2 seconds" : "2 hours");
        s = Regex.Replace(s, @"\b(?:نص|نصف) دقيقه\b", "30 seconds"); s = Regex.Replace(s, @"\b(?:نص|نصف) ساعه\b", "30 minutes"); s = Regex.Replace(s, @"\bربع ساعه\b", "15 minutes");
        // "To the minute", and "a minute".
        s = Regex.Replace(s, @"\b(?:(?:علي|الي|ل|عند|في) )?(?:لل|بال|عال|ال)دقيقه(?: رقم)?(?= \d)", "minute");
        foreach (var (arabic, unit) in new[] { ("دقيقه|دقايق|دقائق", "minutes"), ("ثانيه|ثواني|ثوان", "seconds"), ("ساعه|ساعات", "hours") })
            s = Regex.Replace(s, $@"(?<n>\d+ )?(?<!\S)(?:{arabic})(?!\S)(?<after> \d)?", m => m.Groups["n"].Success ? m.Groups["n"].Value + unit + m.Groups["after"].Value : m.Groups["after"].Success ? unit + m.Groups["after"].Value : "1 " + unit);
        s = Regex.Replace(s, @"\b(?:like|about|around|maybe|roughly|approximately|حوالي|تقريبا|يعني) (?=(?:to |the )?(?:\d|an? |half|another|minute))", "");
        s = Regex.Replace(s, @"\bhalf (?:an? )?minute\b", "30 seconds"); s = Regex.Replace(s, @"\bhalf (?:an? )?hour\b", "30 minutes");
        s = Regex.Replace(s, @"\b(?:an?|another a) (?=(?:hour|minute|min|second|sec)\b)", "1 "); s = Regex.Replace(s, @"\banother (?=(?:hour|minute|min|second|sec)\b)", "another 1 ");
        s = Regex.Replace(s, @"\ba couple(?: of)? (?=(?:hour|minute|min|second|sec)s?\b)", "2 ");
        s = Regex.Replace(s, @"\b(\d+) (minute|hour)s? (?:and (?:a|1) half|ونص|و نص)\b", m => $"{m.Groups[1].Value} {m.Groups[2].Value}s 30 {(m.Groups[2].Value == "hour" ? "minutes" : "seconds")}");
        // "اليوتيوب", "باليوتيوب".
        s = Regex.Replace(s, @"(?<!\S)(?:(?<on>ب|ع)?ال)?(?<w>[\u0620-\u064A]{3,})(?!\S)", m => Onyx.Core.Names.Pick(m.Groups["w"].Value, Known) is { Whole: true } name ? (m.Groups["on"].Success ? "on " : "") + name.Value : m.Value);
        return Core.Text.TrimSpaces(Regex.Replace(s, " +", " "));
    }

    private static string Numbers(string s)
    {
        var words = Text.Split(s, ' ');
        var made = new List<string>();
        for (int i = 0; i < words.Count; i++)
        {
            var next = i + 1 < words.Count ? words[i + 1] : "";
            // "Nine oh five".
            if (words[i] is "oh" or "o" && made.Count > 0 && char.IsAsciiDigit(made[^1][0]) && Counts.TryGetValue(next, out var after) && after < 10) continue;
            // "A hundred", "one hundred".
            if (words[i] is "a" && next == "hundred") continue;
            if (!Counts.TryGetValue(words[i], out var n)) { made.Add(words[i]); continue; }
            if (n is > 0 and < 10 && next == "hundred") { n *= 100; i++; }
            else if (n is >= 20 and < 100 && Counts.TryGetValue(next, out var one) && one is > 0 and < 10) { n += one; i++; }
            // "خمسة وثلاثين" is 35.
            else if (n is > 0 and < 10 && next.StartsWith('و'))
            {
                var ten = next.Length > 1 ? next[1..] : i + 2 < words.Count ? words[i + 2] : "";
                if (Counts.TryGetValue(ten, out var tens) && tens is >= 20 and < 100) { n += tens; i += next.Length > 1 ? 1 : 2; }
            }
            made.Add(n.ToString());
        }
        return string.Join(' ', made);
    }

    // ---- pages -----------------------------------------------------------------------------------------------------

    private static readonly string[][] Orderly = { new[] { "first", "1st", "top", "اول" }, new[] { "second", "2nd", "ثاني" }, new[] { "third", "3rd", "ثالث" }, new[] { "fourth", "4th", "رابع" }, new[] { "fifth", "5th", "خامس" } };
    private static readonly string Nth = string.Join("|", Orderly.SelectMany(o => o));
    /// <summary>Words that name no video: the AI has to find out what they mean.</summary>
    private static readonly Regex Points = Core.Text.Rx(@"(?i)\b(?:my|his|her|their|it|that|this|these|those|last|latest|newest|new|next|previous|same|other|another|something|anything|some|any|one|random|first|second|هذا|هذي|هذه|هذاك|اخر|جديد|شي|شيء)\b|^(?:(?:the|an?|some) )?(?:videos?|music|songs?|movies?|فيديو|موسيقي|اغاني|اغنيه)$");

    /// <summary>To a page: "play X on YouTube", "search for X" where the site is in front, "open the first video".</summary>
    private static Local? Watch(string raw, Func<string?>? site)
    {
        var text = Regex.Replace(Router.Clean(raw), Router.Tail, "");
        var said = Core.Text.TrimSpaces(Lead.Replace(OpenTalk.Key(Text.Fold(text)), ""));
        Match Whole(string pattern) => Regex.Match(said, "^(?:" + pattern + ")$", RegexOptions.CultureInvariant);
        // What stands in the words is asked for as it was said, with its marks.
        static string? Rest(string text, string pattern) => Regex.Match(text, "(?i)^(?:(?:please|can you|could you|just|and|now|ممكن|لو سمحت)[, ]+)*(?:" + pattern + ")$", RegexOptions.CultureInvariant) is { Success: true } m ? Core.Text.TrimSpaces(m.Groups["q"].Value).Trim('"', '“', '”') : null;
        bool Plain(string words) => words.Length is > 1 and < 120 && !Points.IsMatch(Text.Fold(words)) && Sites.Match($"search youtube for {words}") is not null;
        if (Rest(text, @"(?:play|watch|put on|شغل|شغلي|شغل لي) (?<q>.+?) (?:on|in|from|على|علي|في|ع|من) (?:the )?(?<at>\S+(?: tube)?)") is { } find)
        {
            var at = text[(text.LastIndexOf(find, StringComparison.Ordinal) + find.Length)..].Trim('"', '”', ' ');
            at = Regex.Replace(at, "(?i)^(?:on|in|from|على|علي|في|ع|من) (?:the )?|^(?:ال)", "");
            return Sites.Name(Regex.Replace(at, "^ال", "")) == "youtube" && Plain(find) ? new Clip.Find(find) : null;
        }
        if (Rest(text, @"(?:search|look|look up|find)(?: up)?(?: for)? (?<q>.+)|(?:ابحث|ابحثلي|ابحث لي|دور|دورلي|دور لي|سيرش)(?: (?:عن|على|علي))? (?<q>.+)") is { } query)
            return Plain(query) && site?.Invoke() is { } at && Sites.Match($"search {at} for {query}") is Step.Web web ? Local.One(web) : null;
        if (Whole($"(?:open|play|click|click on|watch|start|put on|افتح|شغل|اضغط|اضغط علي)(?: the)? (?:ال)?(?<n>{Nth}) (?:1|one|video|result|فيديو|مقطع|نتيجه|واحد)(?: (?:here|on (?:the|this) page|in the (?:list|recommendations)))?") is { Success: true } nth)
            return site?.Invoke() != "youtube" ? null : new Clip.Open(Array.FindIndex(Orderly, o => o.Contains(nth.Groups["n"].Value)) + 1, "");
        if (Whole("(?:open|play|click|click on|watch|start|put on)(?: the)? (?<q>.+?)(?: videos?)?(?: (?:from|in|on) (?:the |my )?(?:recommendations|recommended|recommended videos|suggestions|suggested videos|list|side|page))|(?:open|play|click|click on|watch|start|put on)(?: the)? (?<q>.+?) video|(?:افتح|شغل) (?:ال)?فيديو (?<q>.+?)(?: من (?:المقترحات|الاقتراحات|القايمه|القائمه))?") is { Success: true } named
            && named.Groups["q"].Value is var words and not ("the" or "a" or "an" or "some") && Plain(words) && site?.Invoke() == "youtube") return new Clip.Open(0, words);
        return null;
    }

    /// <summary>
    /// The place in the list of the video that is meant, or null. The name of a video on YouTube ends with its length, which no other link of the
    /// page has, and an advertisement says that it is one.
    /// </summary>
    public static int? Find(Clip.Open clip, IReadOnlyList<Target> shown)
    {
        var seen = new HashSet<string>();
        var videos = Enumerable.Range(0, shown.Count).Where(i => shown[i].Role == "link" && Lasts.Match(shown[i].Label) is { Success: true } m && !Ad.IsMatch(shown[i].Label) && seen.Add(OpenTalk.Key(shown[i].Label[..m.Index]))).ToList();
        if (clip.N > 0) return clip.N <= videos.Count ? videos[clip.N - 1] : null;
        var words = Text.Split(Text.Fold(Router.Key(clip.Words)), ' ').Where(w => w is not ("the" or "a" or "an" or "of")).ToList();
        var hits = videos.Where(i => Text.Split(Text.Fold(Router.Key(shown[i].Label)), ' ') is var title && words.All(title.Contains)).ToList();
        return words.Count > 0 && hits.Count == 1 ? hits[0] : null;
    }

    private const string ArUnit = "(?:ساعة|ساعات|ساعتان|دقيقة|دقائق|دقيقتان|ثانية|ثوانٍ?|ثواني|ثانيتان)";
    /// <summary>"10 minutes, 4 seconds", "6 ساعات و10 دقائق", "ساعة ودقيقة". Not "قبل 3 ساعات", which is when it was put there.</summary>
    private static readonly Regex Lasts = Core.Text.Rx(@"(?i)[\s,]*\b\d+ (?:hours?|minutes?|seconds?)(?:,? (?:and )?\d+ (?:minutes?|seconds?))*$|(?<!(?:قبل|منذ)\s+(?:\d+ )?)(?<=^|\s)(?:\d+ )?" + ArUnit + @"(?: واحدة)?(?:،? و(?:\d+ )?" + ArUnit + @"(?: واحدة)?)*$"),
        Ad = Core.Text.Rx(@"(?i)\b(?:sponsored|ad|advertisement|إعلان|برعاية|ممو[ّ]?ل)\b");

    /// <summary>The name of a tab as the title of its window would be. A browser writes more behind it: "Quiet film - YouTube - Audio playing".</summary>
    public static string Tab(string label) => Regex.Replace(label, $@"(?i)( - (?:{Alt(Pages)}))\b.*$", "$1", RegexOptions.CultureInvariant);

    /// <summary>The first video of a page of results. Its ID comes from a page, so it is one only when it looks like one, and the address is Onyx's own.</summary>
    public static string? FirstId(string page) => Regex.Match(page, "\"videoRenderer\":\\{\"videoId\":\"([A-Za-z0-9_-]{11})\"") is { Success: true } m ? m.Groups[1].Value : null;
}
