using System.Globalization;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Xml.Linq;
using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// Makes pictures in a window of their own, where the owner watches. A drawing (a logo, a card, words) is an SVG that Claude writes: it shows shape
/// by shape while it is written, then Claude looks at it once and corrects it. Everything else is painted by FLUX.2 klein on this PC's graphics card
/// (<see cref="Painter"/>) with Claude as its art director. Both end as a PNG in Pictures\Onyx and on the clipboard.
/// </summary>
internal sealed class Easel(Settings? settings = null) : IDisposable
{
    private const string Artist = """
        You are an illustrator with excellent taste who draws in SVG. Output only the SVG, with no words before or after it and no code fence.
        - First line: <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 W H">, with 1200 900 for wide, 900 1200 for tall and 1000 1000 for square. Then <defs>, then the picture. Every element on a line of its own, never split over lines.
        - It is drawn on the screen in the order you write it: background, large shapes, details, words last.
        - Settle the idea, one light, a palette of 4 to 6 colours and the composition before you write. One clear subject, large, with depth from overlapping, gradients, shadows and highlights. Use smooth curves (C, Q, A), never a figure of bare circles and boxes. 50 to 140 elements.
        - Check positions as you go: nothing overlaps or is cut off by accident, limbs join, and words have room and strong contrast. Words only when asked for, spelled exactly, in <text> with fonts of Windows (Georgia, Segoe UI, Segoe UI Black, Bahnschrift, Gabriola; Arabic: Segoe UI with direction="rtl").
        - Only path, circle, ellipse, rect, line, polygon, polyline, text, tspan, g, defs, linearGradient, radialGradient, stop, clipPath, filter with feGaussianBlur. No image, style, script, animation, use or links.
        """;
    // The model takes prose, has no negative prompt, and falls back to a smooth photo look wherever the medium is only named: tried on 24 December with ten styles.
    private const string Director = """
        You are the art director of a painter: FLUX.2 klein, an image model that paints exactly what flowing prose describes. It has no taste of its own, so yours decides. The picture should be one that the owner hangs on a wall.
        The first message is a wish. Answer with exactly three lines and nothing else:
        style: the style of the wish, or the one that suits it best (oil painting, watercolour, anime, 3D, photo, ink, pencil, pastel, fantasy, woodblock, or another that they named)
        the first prompt
        the second prompt, for a clearly different composition: another framing, pose, setting or light
        Each prompt is one line of 80 to 120 words:
        - Begin with the medium and how it is made, then describe every part of the subject in the terms of that medium. Oil: rich, fluid, visible brushwork, long strokes that follow the form, soft lost edges, creamy lights over transparent dark glazes, a loose painterly background; never the words impasto, palette knife or ridges, which come out as cracked plastic. Watercolour: wet-into-wet washes that bloom, bare white paper as the light, only eyes and accents crisp. Anime: clean ink outlines, flat cel shading, a luminous painted sky. 3D: a modern family animation feature, rounded appealing shapes, big eyes, plush groomed fur, soft studio light. Photo: camera, lens and aperture, natural light, real texture. Ink: sumi-e, monochrome, a few strokes of a large wet brush, dry-brush streaks, much empty rice paper. Pencil: graphite, cross-hatching along the form, no colour, unfinished edges. Pastel: chalk strokes laid side by side on dark toned paper. Fantasy: cinematic concept art, rim light, mist. Woodblock: ukiyo-e, carved flowing outlines, flat graded colour. Loose media stay loose: in watercolour, ink and pastel speak of washes, strokes and gaps, since words such as fur detail, whiskers and stripes turn them into a photograph.
        - One subject, large, wholly inside the frame, in a clear pose that is easy to paint: say where head, eyes, legs, tail and hands are, their number where it can go wrong, and the expression. Sharp, bright, matching eyes are the focus. Hands rest or are out of sight unless the wish needs them.
        - One light with its direction and colour, a palette of 3 to 5 named colours, a foreground and a background that give depth, and the feeling. The background serves the subject: at most one further thing, and only if it tells something.
        - Write only what is there, never what is not. No names of living artists, no words such as masterpiece or 8k.
        - Nothing is written anywhere in the picture: no signature, seal, stamp, logo, watermark or lettering, unless the wish asks for words; those stand in "double quotes". Do not speak of it in the prompt, since what is named gets painted. End instead with what alone fills the edges, such as: All four corners hold nothing but loose olive brushstrokes.
        - Every detail of the wish is in both prompts. What it leaves open you decide with taste, and never the first idea that everybody has.
        The second message shows the four tries as 1 to 4 (1 and 2 from the first prompt). Look at them as a strict judge: look for writing in every corner and margin, which is a mistake unless the wish asks for it, count legs, paws, tails, ears, fingers and eyes, check that both eyes match and that limbs join, then style, beauty and the wish. Answer with exactly two lines and nothing else:
        the number of the best
        up to three short orders to the retoucher, each about one visible thing and its place, such as: Remove the signature in the lower right corner. Give the cat one tail, on the left. Only for what anybody would call a mistake: a signature, a limb too many, eyes that do not match. He overdoes matters of taste, light, sheen and glints, so leave those alone. Or: none
        """;
    private static readonly HashSet<string> Known = new("svg g defs path circle ellipse rect line polygon polyline text tspan linearGradient radialGradient stop clipPath mask filter feGaussianBlur feOffset feMerge feMergeNode feBlend feFlood feComposite feColorMatrix feDropShadow title desc".Split(' '));
    private static readonly Regex Tag = new("<(/?)([A-Za-z]+)[^<>]*?(/?)>", RegexOptions.CultureInvariant), Outside = new(@"url\(\s*['""]?(?!#)[^)]*\)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>What needs clean shapes and right letters. The AI calls "an anime cat" a drawing one time in five, because the owner said "draw": what names a painted style and is none of these is painted.</summary>
    private static readonly Regex Lettered = new(@"""|\b(logo|card|poster|diagram|symbol|icon|sign|banner|invitation|flyer|chart|map|text|letter(s|ing)?|words?|says|saying)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>Words that often end in a picture.</summary>
    internal static readonly Regex Wanted = new(@"\b(draw|paint|sketch|illustrate)\b|\b(make|create|generate|design|give|want)\b.{0,40}\b(picture|painting|photo|image|drawing|logo|poster|portrait|wallpaper)s?\b|\b[اأ]?رسم(ة|لي)?\b|\bصورة\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>One picture at a time, and one question about a style. A picture does not wait for a question.</summary>
    private readonly SemaphoreSlim one = new(1, 1), offers = new(1, 1);
    // What this asks of the PC and of Claude. Fields, so that a check can run all the rest and no window opens, no picture lands beside the owner's
    // and no turn of their plan is spent.
    internal Painter painter = new();
    internal Func<string, string?, IBrain> Claude = (instructions, key) => new ClaudeSession("claude-opus-5-6", false, Path.Combine(Settings.LocalFolder, "brain"), instructions: instructions, key: key);
    internal Action Show = Open;
    internal Action<string> Copy = ToClipboard;
    internal static string Pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Onyx");
    /// <summary>What the window shows, each state of it and each painted picture have a number. From the clock, because a window can stay open while Onyx starts again, and it knows the old numbers.</summary>
    private int job = Seconds, rev = Seconds, arts = Seconds;
    /// <summary>The number of the window while it waits for the picture after a question about the style.</summary>
    private int waits;
    private static int Seconds => (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    /// <summary>Warm since the styles were offered, so that the picture does not wait for its start.</summary>
    private IBrain? director;
    /// <summary>What pays for them, see <see cref="Key"/>.</summary>
    private string? directorKey;
    /// <summary>What the window shows of a painting: how it is painted, its size, the numbers of its tries, the best of them and the finished one.</summary>
    private (string? Manner, string Style, int[] Size, List<int> Tries, int Pick, int Final) shown = Nothing;
    private static (string?, string, int[], List<int>, int, int) Nothing => (null, "", new[] { 0, 0 }, new(), 0, 0);
    /// <summary>The newest picture, which "make the sky darker" is about. A photo has no SVG.</summary>
    private (string Png, string? Svg, Style? Style)? last;

    private static string Here => Path.Combine(Settings.LocalFolder, "easel");
    private static readonly string? Edge = new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }
        .Select(f => Path.Combine(Environment.GetFolderPath(f), "Microsoft", "Edge", "Application", "msedge.exe")).FirstOrDefault(File.Exists);

    /// <summary>For <see cref="Engine.Paint"/>.</summary>
    public async Task<string> Make(Step.Picture what, Action<string> says, CancellationToken token)
    {
        if (Edge is null) throw new Miss("Making pictures needs Microsoft Edge on this PC");
        Key();
        if (what.Kind == "change" && !File.Exists(last?.Png)) throw new Miss("There is no picture to change yet. Make a new one with picture drawing or picture photo");
        if (what.Kind == "stopped") { if (job == waits) Tell("Stopped", over: true); return ""; }
        if (what.Kind == "styles")
            try { return await Offer(what.Text, token); }
            catch (Exception e) when (e is not OperationCanceledException) { Failed("styles", e); throw new Miss("The styles could not be shown"); }
        await one.WaitAsync(token);
        try
        {
            job++; shown = Nothing;
            Directory.CreateDirectory(Here); Directory.CreateDirectory(Pictures);
            var before = what.Kind == "change" ? last : null;
            var png = Path.Combine(Pictures, Named(what.Text, DateTime.Now));
            var photo = what.Kind == "photo" || before is { Svg: null } || what.Kind == "drawing" && painter.Here && Style.Of(what.Text) is not null && !Lettered.IsMatch(what.Text);
            says(before is null ? photo ? "Painting it" : "Drawing it" : "Changing it");
            if (photo) last = (png, null, before is { } b ? await Alter(what.Text, b.Png, b.Style, png, token) : await Compose(what, png, says, token));
            else
            {
                if (before is null) Tell();
                Show();
                var svg = await Draw(what, before?.Svg, png, says, token);
                last = (png, svg, null);
                Tell(Saved, svg, done: true, change: true);
            }
            Copy(png);
            return $"made the picture. It is on the owner's screen, saved as {png}, and on the clipboard";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { Tell("Stopped"); throw; }
        // Whatever it was: the window must not go on as if it painted, and the AI must hear of it.
        catch (Exception e)
        {
            Failed("picture", e);
            var late = e is TimeoutException or OperationCanceledException;
            Tell(late ? "It took too long" : "It did not work");
            if (e is Miss) throw;
            throw new Miss(late ? "The picture took too long" : e is BrainError ? "The picture did not work: " + e.Message : "The picture did not work");
        }
        finally { one.Release(); }
    }

    private const string Saved = @"Saved in Pictures\Onyx";

    /// <summary>Only the kind of a failure goes to the log: its message can hold the name of the picture, which is what the owner said.</summary>
    internal static void Failed(string what, Exception e) => AppLog.Info("easel", $"{what}: {e.GetType()}{(e.InnerException is { } i ? " <- " + i.GetType() : "")}");

    /// <summary>The owner's API key when they pay Claude with one, null for their plan. A key that is missing never falls back to the plan.</summary>
    private string? Key() => settings is not { Model.Paid: true } ? null
        : settings.Model.KeyName is { } server && Secrets.Store.Get(server) is { Length: > 0 } key ? key : throw new Miss("Type the API key first.");

    /// <summary>A director who is ready, on the key of now: one made before the owner chose another way to pay is replaced.</summary>
    private IBrain Warmed()
    {
        var key = Key();
        if (director is not null && directorKey == key) return director;
        (director as IDisposable)?.Dispose();
        (director, directorKey) = (Claude(Director, key), key);
        director.Warm();
        return director;
    }

    /// <summary>Words that ask for a picture, before the AI has read them. It may still decide otherwise.</summary>
    internal static readonly Regex Wished = new(@"\b(draw|sketch)\b(?! (out|up)\b| (a |an |the )?(line|border|box|table|arrow|conclusion|attention)s?\b)|\bpaint (me|us|a|an|the|my)\b|(?<!\p{L})[اأإ]رسم", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>The painter and its director start while the AI reads such words: both together take longer than that. A director nobody needed ends again.</summary>
    internal async void Ready()
    {
        try
        {
            if (Edge is null || !painter.Here || one.CurrentCount == 0) return;
            var mine = Warmed();
            _ = painter.Warm();
            await Task.Delay(60_000);
            if (director == mine) { (mine as IDisposable)?.Dispose(); director = null; }
        }
        // Without a key: the picture itself says so.
        catch (Exception e) { Failed("ready", e); }
    }

    // ---- the styles --------------------------------------------------------------------------------------------

    /// <param name="Manner">How the window paints it: one of the manners in easel.html.</param>
    internal sealed record Style(string Name, string Manner, string Words)
    {
        public static readonly IReadOnlyList<Style> All = new Style[]
        {
            new("Oil painting", "oil", @"\boil\b|زيت"), new("Watercolour", "water", @"\bwater ?colou?rs?\b|مائي"), new("Anime", "cel", @"\b(anime|manga)\b|[اأ]نمي|مانجا"),
            new("3D", "air", @"\b(3 ?-?d|three-d)\b|ثلاثي|ثري دي"), new("Photo", "air", @"\b(photo(graph)?s?|photoreal\w*|realistic)\b|واقعي|فوتو"), new("Ink", "ink", @"\b(ink|sumi-?e)\b|حبر"),
            new("Pencil", "pencil", @"\b(pencil|graphite|charcoal|sketch)\b|رصاص|فحم"), new("Pastel", "oil", @"\b(pastels?|chalk)\b|باستيل|طباشير"),
            new("Fantasy", "air", @"\bfantasy\b|خيال|فانتازيا"), new("Woodblock", "cel", @"\b(wood(block|cut)|ukiyo-?e)\b|خشب|[أا]وكيو"),
        };
        public string File => $"style-{Name.Split(' ')[0].ToLowerInvariant()}.jpg";
        private int In(string text) => Regex.Match(text, Words, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) is { Success: true } m ? m.Index : -1;
        /// <summary>The first style these words name.</summary>
        public static Style? Of(string text) => All.Where(s => s.In(text) >= 0).MinBy(s => s.In(text));
        /// <summary>The styles that a question offers, in its order, so that "the second one" is the same on the screen. Empty when it is no question about styles.</summary>
        public static IReadOnlyList<Style> Offered(string question) => All.Where(s => s.In(question) >= 0).OrderBy(s => s.In(question)).ToList() is { Count: >= 3 } some ? some : Array.Empty<Style>();
    }

    /// <summary>The styles of the question as cards. The name of the one that is clicked; the answer by voice or by key cancels it. The painter and its director get ready meanwhile.</summary>
    private async Task<string> Offer(string question, CancellationToken token)
    {
        await offers.WaitAsync(token);
        try
        {
            var styles = Style.Offered(question);
            // A page can say something to a program without a server: in the title of its window. The key is new each time, so only this page can answer.
            var key = Guid.NewGuid().ToString("N")[..8];
            await one.WaitAsync(token);
            var mine = ++job;
            try
            {
                shown = Nothing;
                Directory.CreateDirectory(Here);
                Warmed();
                _ = painter.Warm();
                foreach (var s in styles) Unpack(s.File);
                Tell("Say it, or click one", cards: styles.Select(s => new { name = s.Name, file = s.File }).ToArray(), key: key);
                Show();
            }
            finally { one.Release(); }
            try
            {
                // Edge needs a moment to open.
                for (var alone = 0; job == mine && alone <= 100; await Task.Delay(100, token))
                {
                    var title = Window() is not 0 and var w ? Native.Title(w) : "";
                    if (Clicked(title, key) is > 0 and var n && n <= styles.Count) return styles[n - 1].Name;
                    alone = title.Length == 0 ? alone + 1 : 0;
                }
                // Another picture has the window now, or the owner closed it: they will say it. Until then the next question has no cards, since a click would answer this one.
                await Task.Delay(-1, token);
                return "";
            }
            finally { if (job == mine) { waits = ++job; Tell("One moment", over: true); } }
        }
        finally { offers.Release(); }
    }

    /// <summary>The card that the page names in its title, or 0. Edge writes "- [Guest]" behind it, in its own language.</summary>
    internal static int Clicked(string title, string key) => Regex.Match(title, $@"^Onyx(?:: |{Blank}+){key} (\d{{1,2}})\b") is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;

    // ---- paintings ---------------------------------------------------------------------------------------------

    /// <summary>The director writes two prompts, four tries are painted, the director picks one and says what is wrong with it, and that is repaired while the picture gets larger.</summary>
    private async Task<Style?> Compose(Step.Picture what, string png, Action<string> says, CancellationToken token)
    {
        var (w, h) = what.Shape switch { "tall" => (832, 1216), "square" => (1024, 1024), _ => (1216, 832) };
        var style = Style.Of(what.Text);
        shown = (style?.Manner ?? "air", style?.Name ?? "", new[] { w, h }, new(), 0, 0);
        Tell();
        Show();
        _ = painter.Warm();
        var mine = Warmed();
        using var ends = mine as IDisposable;
        director = null;
        var watch = Stopwatch.StartNew();
        // Without the director the wish itself is painted: plainer, but there.
        var prompts = new List<string>();
        await using (var lines = mine.Lines($"Shape: {what.Shape}. The wish: {what.Text}", null, token).GetAsyncEnumerator(token))
        {
            var tries = new List<byte[]>();
            if (await Next() is { } said && Style.Of(said) is { } chosen && style is null) { style = chosen; shown.Manner = chosen.Manner; shown.Style = chosen.Name; }
            for (int i = 0; i < 4; i++)
            {
                if (i is 0 or 2) prompts.Add(await Next() ?? prompts.LastOrDefault() ?? what.Text);
                AppLog.Info("easel", $"try {i + 1} after {watch.ElapsedMilliseconds} ms");
                tries.Add(await painter.Paint(prompts[^1], w, h, null, token));
                shown.Tries.Add(Art(tries[^1]));
                Tell();
            }
            says("Looking them over");
            var (pick, repair) = await Judge(tries);
            shown.Pick = pick; Tell();
            AppLog.Info("easel", $"try {pick} after {watch.ElapsedMilliseconds} ms, {repair.Length} letters to repair");
            var best = tries[pick - 1];
            // The try gives it nearly all, so two steps do: beside four, in twenty pictures of seven styles, nothing was less fine and no order less obeyed.
            // Where other programs fill the graphics memory the large one takes minutes. The best try is a whole picture already.
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(40_000);
            try { best = await painter.Paint(Order(repair, prompts.Any(p => p.Contains('"')), style), w * 3 / 2, h * 3 / 2, best, limit.Token, 2); }
            catch (Exception e) when (e is IOException or HttpRequestException or TimeoutException || e is OperationCanceledException && !token.IsCancellationRequested) { Failed("large", e); }
            await Finish(best, png, false, token);
            AppLog.Info("easel", $"finished after {watch.ElapsedMilliseconds} ms");
            return style;

            async Task<string?> Next()
            {
                try { while (await lines.MoveNextAsync()) if (lines.Current.Trim() is { Length: > 0 } line) return line; }
                catch (BrainError e) { Failed("director", e); }
                return null;
            }
        }

        async Task<(int Pick, string Repair)> Judge(List<byte[]> tries)
        {
            try
            {
                using var sheet = Sheet(tries, w, h);
                var said = new List<string>();
                await foreach (var line in mine.Lines("These are the tries.", Capture.Small(sheet, new RectD(0, 0, sheet.Width, sheet.Height), false), token)) if (line.Trim() is { Length: > 0 } l) said.Add(l);
                return Verdict(string.Join("\n", said), tries.Count);
            }
            catch (BrainError e) { Failed("judge", e); return (1, ""); }
        }
    }

    /// <summary>What the last pass is told. The painter signs its pictures with invented names and seals, some too small for the judge to see: so it always takes writing out, unless the wish asked for words.</summary>
    internal static string Order(string repair, bool words, Style? style) =>
        $"{repair} {(words ? "" : "Remove every signature, seal, stamp, logo, watermark and written character, and continue there what surrounds it. ")}Keep everything else exactly the same: the same {(style?.Name ?? "picture").ToLowerInvariant()}, pose, light, colours, contrast and visible strokes.".Trim();

    /// <summary>What the director says of the tries: the best one, and what to repair in it.</summary>
    internal static (int Pick, string Repair) Verdict(string said, int count)
    {
        var m = Regex.Match(said, @"[1-9]");
        var rest = m.Success ? Regex.Replace(said[(m.Index + 1)..], @"\s+", " ").Trim(' ', '.', ':', '*') : "";
        return (m.Success && m.Value[0] - '0' <= count ? m.Value[0] - '0' : 1, rest.Length == 0 || rest.StartsWith("none", StringComparison.OrdinalIgnoreCase) ? "" : rest + ".");
    }

    /// <summary>The tries with their numbers in one picture.</summary>
    private static Bitmap Sheet(List<byte[]> tries, int w, int h)
    {
        const int gap = 12;
        var sheet = new Bitmap(w * 2 + gap, h * 2 + gap);
        using var g = Graphics.FromImage(sheet);
        using var font = new Font("Segoe UI", 60, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
        for (int i = 0; i < tries.Count; i++)
        {
            using var stream = new MemoryStream(tries[i]); using var one = Image.FromStream(stream);
            var (x, y) = (i % 2 * (w + gap), i / 2 * (h + gap));
            g.DrawImage(one, x, y, w, h);
            g.FillRectangle(Brushes.Black, x, y, 70, 84); g.DrawString($"{i + 1}", font, Brushes.White, x + 4, y);
        }
        return sheet;
    }

    private async Task<Style?> Alter(string wish, string before, Style? style, string png, CancellationToken token)
    {
        int w, h;
        using (var was = new Bitmap(before)) (w, h) = (was.Width / 16 * 16, was.Height / 16 * 16);
        // Another style is another manner of painting it.
        style = Style.Of(wish) ?? style;
        shown = (style?.Manner ?? "air", style?.Name ?? "", new[] { w, h }, new(), 0, 0);
        Tell(change: true);
        Show();
        await Finish(await painter.Paint(wish.TrimEnd('.', ' ') + ". Keep everything else exactly the same.", w, h, await File.ReadAllBytesAsync(before, token), token), png, true, token);
        return style;
    }

    private async Task Finish(byte[] picture, string png, bool change, CancellationToken token)
    {
        await File.WriteAllBytesAsync(png, picture, token);
        shown.Final = Art(picture);
        Tell(Saved, done: true, change: change);
    }

    /// <summary>A painted picture for the window, in a file of its own: the page may read what a script gives it and not what a link shows. Sixteen are kept.</summary>
    private int Art(byte[] picture)
    {
        File.WriteAllText(Path.Combine(Here, $"art{++arts % 16}.js"), $"onyxArt({arts},\"data:image/png;base64,{Convert.ToBase64String(picture)}\")");
        return arts;
    }

    // ---- drawings ----------------------------------------------------------------------------------------------

    private async Task<string> Draw(Step.Picture what, string? before, string png, Action<string> says, CancellationToken token)
    {
        var artist = Claude(Artist, Key());
        using var ends = artist as IDisposable;
        artist.Effort("medium");
        var svg = await Write(before is null ? $"Shape: {what.Shape}. Draw this: {what.Text}" : $"This is the picture now:\n{before}\n\nChange it: {what.Text}\nKeep every line that the change does not touch exactly as it is. Write the whole SVG.",
            null, show: before is null) ?? throw new BrainError("Claude did not write a picture");
        await Print(svg, png, token);
        if (before is not null) return svg;
        Tell(svg: svg);
        says("Looking it over");
        Glimpse seen;
        using (var full = new Bitmap(png)) seen = Capture.Small(full, new RectD(0, 0, full.Width / 2.0, full.Height / 2.0), false);
        // Most of the gain is in this one look: shapes that miss each other are plain in the picture and invisible in the code.
        string? better = null;
        try { better = await Write("This is how it came out. Look at it as a strict art director: parts that do not join, clumsy hands or faces, things cut off or overlapping by accident, words that are hard to read, empty or crowded places. If something is wrong, write the whole corrected SVG and keep all good lines exactly as they are. If nothing is, write only OK.", seen, show: false); }
        catch (BrainError e) { Failed("second look", e); }
        if (better is null) return svg;
        // A correction that cannot be shown must not cost the picture that can.
        var second = png + ".new.png";
        try { await Print(better, second, token); File.Move(second, png, true); return better; }
        catch (IOException e) { Failed("second look", e); return svg; }

        async Task<string?> Write(string ask, Glimpse? picture, bool show)
        {
            var text = new StringBuilder(); var shown = Environment.TickCount64;
            await foreach (var line in artist.Lines(ask, picture, token))
            {
                text.Append(line).Append('\n');
                if (!show || Environment.TickCount64 - shown < 400) continue;
                shown = Environment.TickCount64;
                if (Clean(text.ToString()) is { } part) Tell(svg: part);
            }
            return Clean(text.ToString());
        }
    }

    /// <summary>
    /// The SVG in this text with only what a drawing needs, closed where it breaks off. Null when there is none. What stands on the screen can
    /// find its way into the words Claude draws from, so nothing in it may run or load anything.
    /// </summary>
    internal static string? Clean(string text)
    {
        var from = text.IndexOf("<svg", StringComparison.Ordinal);
        if (from < 0) return null;
        text = text[from..];
        var end = text.IndexOf("</svg>", StringComparison.Ordinal);
        text = end >= 0 ? text[..(end + 6)] : text[..(text.LastIndexOf('>') + 1)];
        var open = new Stack<string>();
        foreach (Match m in Tag.Matches(text))
            if (m.Groups[1].Length > 0) { if (open.Count > 0) open.Pop(); }
            else if (m.Groups[3].Length == 0) open.Push(m.Groups[2].Value);
        try
        {
            var root = XElement.Parse(text + string.Concat(open.Select(t => $"</{t}>")));
            if (root.Name.LocalName != "svg" || Size(root) is null) return null;
            root.DescendantNodes().Where(n => n is not (XElement or XText)).ToList().ForEach(n => n.Remove());
            root.Descendants().Where(e => !Known.Contains(e.Name.LocalName)).ToList().ForEach(e => e.Remove());
            root.DescendantsAndSelf().Attributes().Where(a => !a.IsNamespaceDeclaration && (a.Name.LocalName.StartsWith("on", StringComparison.OrdinalIgnoreCase)
                || (a.Name.LocalName == "href" && !a.Value.StartsWith('#')) || Outside.IsMatch(a.Value) || a.Value.Contains('\\'))).ToList().ForEach(a => a.Remove());
            return root.ToString(SaveOptions.DisableFormatting);
        }
        catch (System.Xml.XmlException) { return null; }
    }

    private static (int W, int H)? Size(XElement svg)
    {
        var box = ((string?)svg.Attribute("viewBox") ?? "").Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
        return box.Length == 4 && double.TryParse(box[2], System.Globalization.CultureInfo.InvariantCulture, out var w) && double.TryParse(box[3], System.Globalization.CultureInfo.InvariantCulture, out var h)
            && w is >= 100 and <= 4000 && h is >= 100 and <= 4000 ? ((int)w, (int)h) : null;
    }

    /// <summary>The drawing as a PNG with twice its pixels, by an Edge that nobody sees.</summary>
    private static async Task Print(string svg, string png, CancellationToken token)
    {
        var (w, h) = Size(XElement.Parse(svg))!.Value;
        var file = Path.Combine(Here, "print.svg");
        await File.WriteAllTextAsync(file, svg, token);
        File.Delete(png);
        using var edge = Browser("easel-print", "--inprivate", "--headless=new", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=2", $"--window-size={w},{h}", $"--screenshot={png}", new Uri(file).AbsoluteUri);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(30_000);
        try { await edge.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException) { edge.Kill(true); token.ThrowIfCancellationRequested(); }
        if (!File.Exists(png)) throw new IOException("Edge made no picture");
    }

    // ---- the window --------------------------------------------------------------------------------------------

    /// <summary>With a folder of its own Edge is a program of its own, which ends when its window closes and never mixes with the owner's tabs. A new
    /// folder alone is not enough, since Edge signs that in with the Windows account and fetches the owner's extensions and all else: so always as a
    /// guest, or InPrivate where a picture is printed, which a guest may not.</summary>
    private static Process Browser(string folder, params string[] with)
    {
        var info = new ProcessStartInfo(Edge!) { UseShellExecute = false };
        foreach (var a in with.Prepend("--disable-extensions").Prepend("--disable-sync").Prepend("--no-first-run").Prepend("--user-data-dir=" + Path.Combine(Settings.LocalFolder, folder))) info.ArgumentList.Add(a);
        return Process.Start(info) ?? throw new IOException("Edge did not start");
    }

    /// <summary>A sign without ink. The page fills its title with them, so that what Edge writes behind it ("- [Guest]") and the click stay out of sight.</summary>
    private const char Blank = '\u2800';

    /// <summary>By its title and not by its program: a window left open by the Onyx before this one takes the new start and hands back nothing.</summary>
    private static nint Window()
    {
        nint open = 0;
        Native.EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h) || Native.ClassName(h) != "Chrome_WidgetWin_1" || !Regex.IsMatch(Native.Title(h), $@"^Onyx(: |{Blank}| - \[|$)")) return true;
            open = h; return false;
        }, 0);
        return open;
    }

    private static void Open()
    {
        if (Window() is not 0 and var open) { _ = Native.RaiseAsync(open); return; }
        Unpack("easel.html");
        Browser("easel-window", "--guest", "--window-size=1180,940", "--app=" + new Uri(Path.Combine(Here, "easel.html")).AbsoluteUri).Dispose();
    }

    private static void Unpack(string name) { using var from = typeof(Easel).Assembly.GetManifestResourceStream(name)!; using var to = File.Create(Path.Combine(Here, name)); from.CopyTo(to); }

    /// <param name="over">Nothing more may come, such as after "never mind": the page then closes itself.</param>
    private void Tell(string say = "Painting", string? svg = null, bool done = false, bool change = false, object? cards = null, string? key = null, bool over = false)
    {
        var file = Path.Combine(Here, "state.js");
        var state = $"onyx({JsonSerializer.Serialize(new { rev = ++rev, job, say, svg, done, change, cards, key, over, manner = shown.Manner, style = shown.Style, size = shown.Size, tries = shown.Tries, pick = shown.Pick, final = shown.Final })})";
        for (int i = 0; i < 40; i++)
            try { File.WriteAllText(file + ".new", state); File.Move(file + ".new", file, true); return; }
            // The page is reading it.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(25); }
    }

    /// <summary>The time and the first words, so that the owner finds it again.</summary>
    internal static string Named(string words, DateTime now) =>
        $"{now:yyyy-MM-dd HH.mm.ss} {string.Join(' ', Regex.Matches(words, @"[\p{L}\p{N}]+").Select(m => m.Value).Take(6))}".Trim() + ".png";

    /// <summary>As a file and as a picture: chats take the one, Word and Paint the other.</summary>
    private static void ToClipboard(string png)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            try
            {
                var image = new System.Windows.Media.Imaging.BitmapImage();
                image.BeginInit(); image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; image.UriSource = new Uri(png); image.EndInit();
                var both = new DataObject();
                both.SetFileDropList(new() { png }); both.SetImage(image);
                Clipboard.SetDataObject(both, true);
            }
            catch (Exception e) { Failed("picture to the clipboard", e); }
        });
    }

    public void Dispose() { (director as IDisposable)?.Dispose(); painter.Dispose(); }
}

/// <summary>FLUX.2 klein 4B through stable-diffusion.cpp's server, which listens on this PC only. It starts with the first picture and ends two minutes after the last: idle it keeps 1.7 GB of memory and 0.8 GB of the graphics card.</summary>
internal sealed class Painter(string at = "http://127.0.0.1:8368", string? tools = null, int seconds = 30, int restMs = 120_000) : IDisposable
{
    private readonly string home = tools ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "OnyxTools");
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(seconds) };
    private readonly SemaphoreSlim starts = new(1, 1);
    private Process? server;
    private string Exe => Path.Combine(home, "painter", "sd-server.exe");
    public bool Here => File.Exists(Exe);
    private static int painting;
    /// <summary>How often it was asked to paint.</summary>
    private int uses;
    /// <summary>A picture is being made, and little of the graphics card is left for others.</summary>
    public static bool Busy => Volatile.Read(ref painting) > 0;
    /// <summary><see cref="Busy"/> changed. Raised on any thread.</summary>
    public static event Action? Changed;

    /// <summary>Windows ends what is in this when the last handle to it closes, and that is also the end of a program that crashed: so no painter goes on alone and keeps the graphics memory.</summary>
    private static readonly nint together = Together();
    private static nint Together()
    {
        // JOBOBJECT_EXTENDED_LIMIT_INFORMATION as numbers. The fifth holds the flags: JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE.
        var (box, limits) = (CreateJobObjectW(0, 0), new int[36]);
        limits[4] = 0x2000;
        SetInformationJobObject(box, 9, limits, 144);
        return box;
    }
    [DllImport("kernel32.dll")] private static extern nint CreateJobObjectW(nint security, nint name);
    [DllImport("kernel32.dll")] private static extern bool SetInformationJobObject(nint job, int kind, int[] about, int size);
    [DllImport("kernel32.dll")] private static extern bool AssignProcessToJobObject(nint job, nint process);

    /// <summary>Loads the model with a picture that nobody sees, so that the first real one does not wait for it.</summary>
    public async Task Warm()
    {
        try { await Paint("paper", 256, 256, null, CancellationToken.None, 1); }
        catch (Exception e) { Easel.Failed("painter", e); }
    }

    /// <param name="before">The picture to work on. Without one it starts from nothing.</param>
    public async Task<byte[]> Paint(string prompt, int width, int height, byte[]? before, CancellationToken token, int steps = 4)
    {
        Interlocked.Increment(ref uses);
        if (Interlocked.Increment(ref painting) == 1) Changed?.Invoke();
        try { return await Make(prompt, width, height, before, token, steps); }
        finally { if (Interlocked.Decrement(ref painting) == 0) Changed?.Invoke(); _ = Rest(); }
    }

    /// <summary>Its models are out of memory by then, so the next picture waits only 0.2 s longer for the program to start.</summary>
    private async Task Rest()
    {
        var mine = Volatile.Read(ref uses);
        await Task.Delay(restMs);
        await starts.WaitAsync();
        try
        {
            if (mine != Volatile.Read(ref uses) || Busy || server is null) return;
            server.Kill();
            // Its port must be free for the next one.
            await server.WaitForExitAsync();
            server.Dispose();
            server = null;
        }
        catch (Exception e) { Easel.Failed("painter", e); }
        finally { starts.Release(); }
    }

    private async Task<byte[]> Make(string prompt, int width, int height, byte[]? before, CancellationToken token, int steps)
    {
        await Start(token);
        var ask = new
        {
            prompt, width, height, seed = Random.Shared.Next(), preview = "none",
            ref_images = before is null ? Array.Empty<string>() : new[] { Convert.ToBase64String(before) },
            // In one piece a large one no longer fits beside the desktop, and Windows swaps for half a minute.
            vae_tiling_params = new { enabled = width * height > 1_500_000, tile_size_w = 768, tile_size_h = 768, target_overlap = 0.25 },
            sample_params = new { sample_steps = steps, sample_method = "euler", guidance = new { txt_cfg = 1.0 } },
        };
        using var sent = await http.PostAsJsonAsync(at + "/sdcpp/v1/img_gen", ask, token);
        sent.EnsureSuccessStatusCode();
        var id = (await sent.Content.ReadFromJsonAsync<JsonElement>(token)).GetProperty("id").GetString();
        try
        {
            for (var since = Environment.TickCount64; ; await Task.Delay(150, token))
            {
                var now = await http.GetFromJsonAsync<JsonElement>($"{at}/sdcpp/v1/jobs/{id}", token);
                switch (now.GetProperty("status").GetString())
                {
                    case "completed": return now.GetProperty("result").GetProperty("images")[0].GetProperty("b64_json").GetBytesFromBase64();
                    case "failed" or "cancelled": throw new IOException("the picture failed");
                }
                if (Environment.TickCount64 - since > 180_000) throw new TimeoutException();
            }
        }
        catch (OperationCanceledException) { _ = http.PostAsync($"{at}/sdcpp/v1/jobs/{id}/cancel", null, CancellationToken.None); throw; }
    }

    private async Task Start(CancellationToken token)
    {
        // Warming and painting begin together, and there is one server.
        await starts.WaitAsync(token);
        try { await Serve(token); } finally { starts.Release(); }
    }

    private async Task Serve(CancellationToken token)
    {
        if (await Answers()) return;
        var models = Path.Combine(home, "models");
        if (!Here) throw new Miss("The program for realistic pictures is not on this PC. Use picture drawing");
        server?.Dispose();
        var info = new ProcessStartInfo(Exe) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(Exe)! };
        foreach (var a in new[] { "--listen-ip", "127.0.0.1", "--listen-port", $"{new Uri(at).Port}", "--diffusion-model", Path.Combine(models, "flux-2-klein-4b-Q8_0.gguf"), "--vae", Path.Combine(models, "flux2-vae.safetensors"),
                                  "--llm", Path.Combine(models, "Qwen3-4B-Q4_K_M.gguf"), "--cfg-scale", "1.0", "--weight-residency-ttl", "120" }) info.ArgumentList.Add(a);
        server = Process.Start(info)!;
        AssignProcessToJobObject(together, server.Handle);
        for (int i = 0; i < 100; i++) { await Task.Delay(200, token); if (await Answers()) return; if (server is { HasExited: true }) break; }
        throw new IOException("the picture program did not start");

        async Task<bool> Answers()
        {
            // Windows takes two seconds to say that nobody listens at a port, and this list says it at once.
            if (!IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(l => l.Port == new Uri(at).Port)) return false;
            try { using var r = await http.GetAsync(at + "/sdcpp/v1/capabilities", token); return r.IsSuccessStatusCode; }
            catch (HttpRequestException) { return false; }
        }
    }

    public void Dispose() { try { server?.Kill(); } catch (Exception e) { Easel.Failed("painter", e); } http.Dispose(); }
}
