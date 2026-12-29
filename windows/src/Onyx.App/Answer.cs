using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Onyx.App;

/// <summary>
/// What is said, in a bubble that grows with it. The whole text is laid out at once in <see cref="Words"/>, each letter in the place it keeps, and
/// that is also what a screen reader finds. A pen goes along the lines and only uncovers it, so nothing that is written ever moves. What is said to
/// the owner is white on a teal film between two brackets, and its pen is a round dot of light. The owner's own words are smaller and cyan, without
/// the brackets, with a caret and four bars that move with their voice.
/// </summary>
internal sealed class Answer : Grid
{
    /// <summary>Between the letters and the edge of the bubble. The pen has its room there, so the bubble does not change when it is gone.</summary>
    internal const double Across = 18, UpDown = 11;
    /// <summary>In seconds: how long what was said before takes to go, when the pen begins, and how long it needs at most for a text that nobody speaks.</summary>
    internal const double Gone = 0.12, Begins = 0.08, Quick = 0.34;
    /// <summary>
    /// Letters for each second: at least, without a voice, and until a voice begins. So many letters the pen is ahead of the voice, for a word is seen
    /// while it is said. And where it is further ahead than that, it goes on this slowly until the voice has caught up, and never stands still.
    /// </summary>
    private const double Least = 70, Pace = 14, Ahead = 4, Creep = 4;
    /// <summary>In seconds: when all is written the dot slips out of the bubble, stays, and is gone.</summary>
    private const double Slips = 0.35, Stays = 0.65, Fades = 0.9;
    /// <summary>In parts of the size of the letters: between the last one and the dot.</summary>
    private const double Behind = 0.2;
    /// <summary>The four bars and what is left before them.</summary>
    internal const double Bars = 34;
    /// <summary>What the sign of a failure takes before the words. 0: it is none.</summary>
    internal double Lead { get; private set; }

    public TextBlock Words { get; } = new() { TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.WordEllipsis, FontFamily = Look.Large, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(Across, UpDown, Across, UpDown) };
    private readonly Cut bubble = new() { CornerRadius = Sheet.Corners, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly Shadow shadow = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly Before before = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-2000, 0, -2000, 0) };
    private readonly Sign sign = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    private readonly Pen pen;
    private readonly TranslateTransform aside = new();
    private string text = "";
    private bool theirs, hears;

    /// <summary>One letter, or a word that reads against its line: how many letters are written with it, its line, where it begins and ends, and the line it stands on.</summary>
    private readonly record struct Letter(double Upto, int Line, double From, double To, double Base);
    private Letter[]? letters;
    /// <summary>The size the letters were measured at.</summary>
    private Size taken;
    /// <summary>The widest line and the height of all of them.</summary>
    private Size full;
    private double begun, last, upTo, speed, done, wide, high, starts;
    /// <summary>The line that is being written, and how far. The pen shows that one, and <see cref="Words"/> those before it.</summary>
    private (int Line, double To, double Base)? writes;
    private Drawing? drawing;
    private readonly double[] bars = new double[4];

    public Answer()
    {
        pen = new Pen(this);
        bubble.RenderTransform = shadow.RenderTransform = Words.RenderTransform = pen.RenderTransform = aside;
        foreach (var part in new UIElement[] { before, shadow, bubble, sign, Words, pen }) Children.Add(part);
        Dress();
    }

    /// <summary>Something is still on its way: letters, the bubble or the dot.</summary>
    internal bool Coming { get; private set; }
    /// <summary>How many letters are written.</summary>
    internal double Written => upTo;
    /// <summary>Where the pen is, in this. Null: there is none.</summary>
    internal (Point At, double Radius, double Much)? Tip { get; private set; }
    /// <summary>The bubble as it is now, in this.</summary>
    internal Rect Bubble => new(aside.X, 0, wide, high);
    internal IReadOnlyList<double> Heard => bars;

    /// <summary>The colours of now.</summary>
    internal void Dress()
    {
        bubble.Background = theirs ? Calm.Glass : Calm.Paper;
        bubble.BorderBrush = theirs ? Calm.Edge : Lead > 0 ? Look.Warn : Calm.Line;
        // An ember all round says more than two corners of light.
        (bubble.BorderThickness, bubble.Bracket) = Lead > 0 ? (new Thickness(2), 0) : (new Thickness(1), theirs ? 0 : 26);
        Words.Foreground = !theirs ? Calm.Ink : text == Stage.Listening ? Calm.Soft : Calm.Light;
        shadow.InvalidateVisual(); sign.InvalidateVisual(); pen.InvalidateVisual();
    }

    /// <param name="heard">The owner says it. What comes to it begins no new text.</param>
    /// <param name="hearing">And they go on speaking.</param>
    /// <param name="wrong">It says that something failed.</param>
    /// <param name="over">The words before can still be seen.</param>
    public void Say(string said, bool heard, bool hearing, bool wrong, bool over)
    {
        if (hears != hearing) (hears, Coming) = (hearing, true);
        // The same words with another face, or beside another bar, go on coming.
        if (said == text && heard == theirs && wrong == Lead > 0 && over) { if (!Look.Motion()) Finish(); return; }
        var on = heard && theirs && over;
        var same = on && text != Stage.Listening ? said.Zip(text).TakeWhile(p => p.First == p.Second).Count() : 0;
        if (over && !on && Look.Motion()) before.Take(this);
        // What was there goes first, and then the new bubble comes.
        if (!on) starts = over ? Gone : 0;
        Words.Text = text = said;
        Lead = wrong ? Sign.Size + 10 : 0;
        Words.Margin = new Thickness(Across + Lead, UpDown, Across, UpDown);
        sign.Margin = new Thickness(Across - 2, UpDown + (Words.LineHeight - Sign.Size) / 2, 0, 0);
        sign.Visibility = wrong ? Visibility.Visible : Visibility.Collapsed;
        FlowDirection = Sheet.Rtl(said) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        // Nobody says "Listening", so nobody writes it.
        (theirs, upTo, letters, speed, done, Coming) = (heard, said == Stage.Listening ? said.Length : Math.Min(upTo, same), null, double.NaN, double.NaN, true);
        if (!on) (wide, high, begun) = (0, 0, double.NaN);
        Dress();
        (Words.Clip, writes) = (Geometry.Empty, null);
        if (!Look.Motion()) Finish();
    }

    /// <summary>The text has its place on the screen.</summary>
    /// <param name="size">The widest line, and the height of all that are shown.</param>
    /// <param name="most">How wide a line can get. The pill has room for that from the first word on, so its middle never moves.</param>
    public void Placed(Size size, double most)
    {
        (full, letters) = (size, null);
        Width = theirs ? most + 2 * Across + Bars : double.NaN;
        if (Coming) return;
        Finish();
        // The caret has a new place.
        Coming = hears && Look.Motion();
    }

    /// <summary>All is there now.</summary>
    public void Finish()
    {
        (Coming, upTo, Tip, writes) = (false, text.Length, null, null);
        Words.Clip = null;
        before.Opacity = 0;
        Show(1);
        (wide, high) = (Widest, full.Height + 2 * UpDown);
        Paint();
    }

    private void Show(double much) => shadow.Opacity = bubble.Opacity = sign.Opacity = Words.Opacity = pen.Opacity = much;

    /// <summary>Where each written letter stands, in this.</summary>
    internal IEnumerable<Rect> Seen => (letters ?? []).Where(l => l.Upto <= upTo + 1e-3).Select(l => new Rect(aside.X + Across + Lead + l.From, UpDown + l.Line * Words.LineHeight, l.To - l.From, Words.LineHeight));

    private double Widest => full.Width + 2 * Across + Lead + (hears ? Bars : 0);

    /// <summary>The next picture.</summary>
    /// <param name="spoken">The voice says it, or will in a moment. The pen is never later than it: when it is over or cut, the rest comes at once.</param>
    /// <param name="told">How much of it the voice has said, 0 to 1. Null: it says nothing yet.</param>
    /// <returns>False: nothing moves any more.</returns>
    public bool Move(double seconds, bool spoken, double? told)
    {
        if (!Coming) return false;
        if (!Look.Motion()) { Finish(); return false; }
        if (double.IsNaN(begun)) begun = last = seconds;
        var (t, passed) = (seconds - begun, Math.Clamp(seconds - last, 0, 0.1));
        last = seconds;
        before.Opacity = 1 - Math.Clamp(t / Gone, 0, 1);
        Show(starts == 0 ? 1 : Math.Clamp((t - starts + 0.02) / 0.1, 0, 1));
        if (letters is null || taken != Words.RenderSize) Take();
        if (letters!.Length == 0) { Finish(); return false; }
        var (all, was) = (letters[^1].Upto, upTo);
        if (t >= Begins + starts || theirs && t >= starts)
        {
            if (spoken && told is { } said) upTo = Math.Max(upTo + Creep * passed, upTo + (said * all + Ahead - upTo) * (1 - Math.Exp(-passed / 0.12)));
            else if (spoken) upTo += Pace * passed;
            else { if (double.IsNaN(speed)) speed = Math.Max(Least, (all - upTo) / Quick); upTo += speed * passed; }
            if (spoken) speed = double.NaN;
        }
        upTo = Math.Min(upTo, all);
        // The next line gets its room before the pen is there, and the pen waits for it.
        var next = letters[At(upTo + (upTo - was) / Math.Max(passed, 0.001) * 0.12)].Line;
        var line = Words.LineHeight;
        var tall = (next + 1) * line + 2 * UpDown;
        high = high == 0 ? line + 2 * UpDown : Math.Abs(tall - high) < 0.3 ? tall : high + (tall - high) * (1 - Math.Exp(-passed / 0.035));
        var room = (int)((high - 2 * UpDown) / line + 0.2);
        if (letters[At(upTo)].Line >= room) upTo = Array.FindLast(letters, l => l.Line < room).Upto - 1e-6;

        var now = At(upTo);
        var (at, end) = (letters[now], upTo >= all);
        var much = Math.Clamp((upTo - (now > 0 ? letters[now - 1].Upto : 0)) / (at.Upto - (now > 0 ? letters[now - 1].Upto : 0)), 0, 1);
        var x = end ? at.To : at.From + (at.To - at.From) * much;
        // A letter is uncovered as the pen goes over it, so the dot is always as far from it. A word that reads the other way is there when the pen is through.
        var written = end || at.To - at.From < Words.FontSize * 1.5 ? x : now > 0 && letters[now - 1].Line == at.Line ? letters[now - 1].To : 0;
        var reach = x;
        foreach (var l in letters.AsSpan(0, now)) reach = Math.Max(reach, l.To);
        // It grows with the pen, and has room for the dot. The pill never gets smaller while words come to it, and closes round them when the owner is silent.
        var hug = Math.Min(Widest, Math.Max(reach + 2 * Across + Lead + (hears ? Bars : theirs ? 0 : Words.FontSize / 2), high));
        wide = theirs && !hears && wide > hug ? hug + (wide - hug) * Math.Exp(-passed / 0.06) : Math.Max(wide, hug);
        // The lines before are only drawn anew when there is one more of them: a long answer would cost three times as much if each letter did that.
        if (end) (Words.Clip, writes) = (null, null);
        else
        {
            if (writes?.Line != at.Line) Words.Clip = new RectangleGeometry(new Rect(-Across, -line, full.Width + 2 * Across, line * (at.Line + 1)));
            writes = (at.Line, written, at.Base);
        }

        if (theirs)
        {
            Tip = null;
            // While they speak it may be wider than its words, and rests all the same.
            if (end && high == tall && t >= starts + 0.1) if (hears) Coming = false; else if (Math.Abs(wide - hug) < 0.5) Finish();
        }
        else
        {
            if (end && double.IsNaN(done)) done = seconds;
            var (r, after) = (Words.FontSize * 0.25, double.IsNaN(done) ? 0 : seconds - done);
            var (inside, outside) = (Across + Lead + x + Behind * Words.FontSize + r, Widest + 8 + r);
            Tip = (new(inside + (outside - inside) * Slip(after / Slips), UpDown + at.Base - r), r, 1 - Math.Clamp((after - Stays) / (Fades - Stays), 0, 1));
            if (after >= Fades) Finish();
        }
        Paint();
        return Coming;

        static double Slip(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
    }

    /// <summary>The four bars follow the voice of the owner, each in its own way.</summary>
    public void Hear(double seconds, double heard, double passed)
    {
        if (!hears) return;
        for (int i = 0; i < bars.Length; i++) bars[i] += (heard * (0.72 + 0.28 * Math.Sin(seconds * (8 + 1.7 * i) + 2.1 * i)) - bars[i]) * (1 - Math.Exp(-passed / 0.05));
        pen.InvalidateVisual();
    }

    /// <summary>The letter that is written after so many.</summary>
    private int At(double upto)
    {
        int low = 0, top = letters!.Length - 1;
        while (low < top) { var half = (low + top) / 2; if (letters[half].Upto > upto) top = half; else low = half + 1; }
        return low;
    }

    private void Paint()
    {
        (shadow.Width, shadow.Height) = (bubble.Width, bubble.Height) = (wide, high);
        // An answer keeps its left edge, for its letters must not move. The pill keeps its middle.
        aside.X = theirs && Width > 0 ? (Width - wide) / 2 : 0;
        pen.InvalidateVisual();
    }

    /// <summary>Where each letter stands, from the drawing of the text itself.</summary>
    private void Take()
    {
        Words.UpdateLayout();
        taken = Words.RenderSize;
        var all = new List<(int Line, double From, double To, double Base, double Many)>();
        void Find(Drawing of, Matrix where)
        {
            if (of is DrawingGroup g) { if (g.Transform is { } t) where = t.Value * where; foreach (var part in g.Children) Find(part, where); }
            else if (of is GlyphRunDrawing { GlyphRun: { } run })
            {
                var (at, whole) = (where.Transform(run.BaselineOrigin), run.AdvanceWidths.Sum());
                var (line, many) = ((int)(at.Y / Words.LineHeight), (double)(run.Characters?.Count ?? run.AdvanceWidths.Count));
                // A name in Latin letters in an Arabic line reads against it, so it is written in one go when the pen is through.
                if ((run.BidiLevel % 2 == 1) == where.M11 > 0) { all.Add((line, at.X - whole, at.X, at.Y, many)); return; }
                var x = at.X;
                foreach (var one in run.AdvanceWidths) all.Add((line, x, x += one, at.Y, many / run.AdvanceWidths.Count));
            }
        }
        if ((drawing = VisualTreeHelper.GetDrawing(Words)) is not null) Find(drawing, Matrix.Identity);
        writes = null;
        double upto = 0;
        letters = all.OrderBy(l => l.Line).ThenBy(l => l.From).Select(l => new Letter(upto += l.Many, l.Line, Math.Min(l.From, full.Width), Math.Min(l.To, full.Width), l.Base)).ToArray();
        if (text == Stage.Listening) upTo = upto;
    }

    /// <summary>What was said before, for as long as it takes to go.</summary>
    private sealed class Before : FrameworkElement
    {
        private Drawing? picture;
        public void Take(Answer from)
        {
            var all = new DrawingGroup();
            using (var d = all.Open())
            {
                var at = from.Bubble;
                if (VisualTreeHelper.GetDrawing(from.bubble) is { } bubble) { d.PushTransform(new TranslateTransform(at.X, 0)); d.DrawDrawing(bubble); d.Pop(); }
                if (from.Lead > 0 && VisualTreeHelper.GetDrawing(from.sign) is { } sign) { d.PushTransform(new TranslateTransform(from.sign.Margin.Left, from.sign.Margin.Top)); d.DrawDrawing(sign); d.Pop(); }
                d.PushTransform(new TranslateTransform(at.X + Across + from.Lead, UpDown)); d.PushClip(from.Words.Clip ?? new RectangleGeometry(new Rect(-Across, -UpDown, at.Width, at.Height)));
                if (VisualTreeHelper.GetDrawing(from.Words) is { } words) d.DrawDrawing(words);
                d.Pop(); d.Pop();
                // The line that was being written, and what wrote it.
                d.PushTransform(new TranslateTransform(at.X, 0));
                if (VisualTreeHelper.GetDrawing(from.pen) is { } pen) d.DrawDrawing(pen);
            }
            (picture, Width, Height, FlowDirection, Opacity) = (all, from.ActualWidth, 0, from.FlowDirection, 1);
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext d) { if (picture is not null) d.DrawDrawing(picture); }
    }

    /// <summary>What writes: the dot, or the caret with the bars.</summary>
    private sealed class Pen(Answer of) : FrameworkElement
    {
        protected override void OnRender(DrawingContext d)
        {
            if (of.writes is { } line && of.drawing is { } words)
            {
                var high = of.Words.LineHeight;
                d.PushTransform(new TranslateTransform(Across + of.Lead, UpDown)); d.PushClip(new RectangleGeometry(new Rect(-Across, line.Line * high, Across + line.To, high)));
                // On whole pixels, as a text stands, or it would step a little when its line is done.
                d.PushGuidelineSet(new GuidelineSet(null, new[] { line.Base }));
                d.DrawDrawing(words);
                d.Pop(); d.Pop(); d.Pop();
            }
            if (of.Tip is { Much: > 0 } tip)
            {
                var light = Look.Accent.Clone();
                // Drawn through PushOpacity each picture of it would cost twice as much.
                light.Opacity = tip.Much;
                d.DrawEllipse(light, null, tip.At, tip.Radius, tip.Radius);
            }
            if (!of.theirs || !of.hears || of.letters is not { Length: > 0 } all) return;
            var (now, size) = (all[of.At(of.upTo)], of.Words.FontSize);
            var x = of.upTo >= all[^1].Upto ? now.To : now.From;
            if (of.text != Stage.Listening) d.DrawRectangle(Calm.Light, null, new Rect(Across + x + 2, UpDown + now.Base - size * 0.92, 1.5, size * 1.15));
            for (int i = 0; i < of.bars.Length; i++)
            {
                var tall = 4 + 13 * Math.Clamp(of.bars[i], 0, 1);
                d.DrawRoundedRectangle(Calm.Light, null, new Rect(of.wide - Across - 21 + i * 6, of.high - UpDown - of.Words.LineHeight / 2 - tall / 2, 3, tall), 1.5, 1.5);
            }
        }
    }
}
