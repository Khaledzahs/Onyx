namespace Onyx.Core.Tests;

/// <summary>Drawn hands, with the fingers up that the name tells.</summary>
public class SignsTests
{
    /// <summary>An upright hand of size 1. A finger that is down has its tip back at the palm.</summary>
    private static PointD[] Hand(bool thumb, bool index, bool middle, bool ring, bool little, double turn = 0)
    {
        var p = new PointD[21];
        p[0] = new(0, 0);
        void Put(int from, params (double X, double Y)[] at) { foreach (var (x, y) in at) p[from++] = new(x, y); }
        if (thumb) Put(1, (-0.3, -0.2), (-0.55, -0.45), (-0.8, -0.65), (-1.0, -0.8)); else Put(1, (-0.3, -0.2), (-0.45, -0.45), (-0.3, -0.65), (-0.05, -0.7));
        var up = new[] { index, middle, ring, little };
        for (var f = 0; f < 4; f++)
        {
            var x = -0.3 + 0.2 * f;
            if (up[f]) Put(5 + 4 * f, (x, -1), (x, -1.4), (x, -1.65), (x, -1.9)); else Put(5 + 4 * f, (x, -1), (x, -1.25), (x, -0.95), (x, -0.7));
        }
        return p.Select(q => new PointD(q.X * Math.Cos(turn) - q.Y * Math.Sin(turn), q.X * Math.Sin(turn) + q.Y * Math.Cos(turn))).ToArray();
    }

    [Theory]
    [InlineData(true, true, true, true, true, HandSign.Palm)]
    [InlineData(false, true, true, true, true, HandSign.None)]
    [InlineData(false, true, true, false, false, HandSign.Two)]
    [InlineData(false, true, false, false, false, HandSign.Point)]
    [InlineData(false, false, false, false, false, HandSign.Fist)]
    [InlineData(false, false, false, false, true, HandSign.None)]
    public void ASignIsReadFromTheFingersThatAreUp(bool thumb, bool index, bool middle, bool ring, bool little, HandSign sign)
    {
        foreach (var turn in new[] { 0, 0.5, -0.5 }) Assert.Equal(sign, Signs.Of(Hand(thumb, index, middle, ring, little, turn)));
    }

    [Fact]
    public void AThumbCountsOnlyUpwards()
    {
        var up = Hand(false, false, false, false, false);
        (up[2], up[3], up[4]) = (new(-0.45, -1.0), new(-0.45, -1.4), new(-0.45, -1.8));
        Assert.Equal(HandSign.Thumb, Signs.Of(up));
        Assert.NotEqual(HandSign.Thumb, Signs.Of(up.Select(p => new PointD(p.X, -p.Y)).ToArray()));
    }

    [Fact]
    public void APinchIsNoFist()
    {
        var pinch = Hand(false, false, true, true, true);
        pinch[4] = new(-0.35, -1.0); pinch[8] = new(-0.3, -1.05);
        Assert.Equal(HandSign.Pinch, Signs.Of(pinch));
        var fist = Hand(false, false, false, false, false);
        fist[4] = fist[8];
        Assert.NotEqual(HandSign.Pinch, Signs.Of(fist));
        Assert.Equal(HandSign.None, Signs.Of(Array.Empty<PointD>()));
    }

    [Fact]
    public void ASignMustBeHeldAndCountsOnce()
    {
        var held = new Held();
        Assert.Equal(HandSign.None, held.Next(HandSign.Palm, 0));
        Assert.Equal(HandSign.None, held.Next(HandSign.Palm, 400));
        Assert.Equal(HandSign.Palm, held.Next(HandSign.Palm, 500));
        Assert.Equal(HandSign.None, held.Next(HandSign.Palm, 900));
        // One lost picture: the hand that is still up does not count again.
        held.Next(HandSign.None, 1000);
        Assert.Equal(HandSign.None, held.Next(HandSign.Palm, 1100));
        Assert.Equal(HandSign.None, held.Next(HandSign.Palm, 1190));
        Assert.Equal(HandSign.None, held.Next(HandSign.Fist, 1200));
        Assert.Equal(HandSign.None, held.Next(HandSign.Fist, 2100));
        Assert.Equal(HandSign.Fist, held.Next(HandSign.Fist, 2200));
        held.Next(HandSign.Pinch, 3000);
        Assert.Equal(HandSign.Pinch, held.Next(HandSign.Pinch, 3120));
        Assert.Equal(HandSign.Pinch, held.Next(HandSign.Pinch, 3200));
    }

    [Fact]
    public void AFaceIsLearnedOnlyFromOnePerson()
    {
        float[] Face(double angle) => new[] { (float)Math.Cos(angle), (float)Math.Sin(angle) };
        var mine = Enumerable.Range(0, FaceKey.Looks).Select(i => Face(0.02 * i)).ToList();
        var key = FaceKey.Learn(mine, DateTime.Now)!;
        Assert.True(key.Is(Face(0.1)));
        Assert.False(key.Is(Face(1.5)));
        Assert.Null(FaceKey.Learn(mine.Take(5).ToList(), DateTime.Now));
        Assert.Null(FaceKey.Learn(mine.Append(Face(2)).ToList(), DateTime.Now));
    }

    [Theory]
    [InlineData("later 2026-12-27 09:00 \"Call the garage\"", "2026-12-27 09:00", false)]
    [InlineData("later daily 07:30 \"Call the garage\"", "0001-01-01 07:30", true)]
    public void AReminderCanHaveATimeOfTheClock(string line, string at, bool daily)
    {
        var t = Assert.IsType<Step.Timed>(Step.Parse(line));
        Assert.Equal((at, daily, "Call the garage"), (t.At!.Value.ToString("yyyy-MM-dd HH:mm"), t.Daily, t.Text));
    }

    [Theory]
    [InlineData("later daily 25:00 \"x\"")]
    [InlineData("later tomorrow 09:00 \"x\"")]
    [InlineData("later 2026-12-27 \"x\"")]
    [InlineData("later daily 07:30 \"\"")]
    public void ATimeThatIsNoneIsLeftOut(string line) => Assert.Null(Step.Parse(line));

    [Fact]
    public void OneReminderCanBeDroppedByItsWords() => Assert.Equal(new Step.Timed(0, "Call the garage"), Step.Parse("later off \"Call the garage\""));

    [Theory]
    [InlineData("remind me tomorrow at nine to call the garage", true)]
    [InlineData("say good morning every day at 7", true)]
    [InlineData("ذكرني بكرة أتصل بالكراج", true)]
    [InlineData("Remind me tomorrow at nine to call the garage", true)]
    [InlineData("Every day at 7 say good morning", true)]
    [InlineData("tell me at five to leave", true)]
    [InlineData("Tell me at half past seven to leave", true)]
    [InlineData("let me know at 5 pm that the meeting starts", true)]
    [InlineData("alert me at 5", true)]
    [InlineData("say good night at 23:30", true)]
    [InlineData("at nine tomorrow tell me to call the garage", true)]
    [InlineData("tell me tonight to lock the door", true)]
    [InlineData("every Monday at nine say good morning", true)]
    [InlineData("don't let me forget to call mum at six", true)]
    [InlineData("فكرني اتصل على امي بكرة", true)]
    [InlineData("نبهني الظهر", true)]
    [InlineData("صحيني الساعة سبعة", true)]
    [InlineData("حط منبه الساعة سبعة", true)]
    [InlineData("كل ليلة قول تصبح على خير", true)]
    [InlineData("قول لي الساعة خمسة اطلع", true)]
    [InlineData("open Discord", false)]
    [InlineData("tell me the time", false)]
    [InlineData("say hello to Sara", false)]
    [InlineData("write to Sara that we meet tomorrow at five", false)]
    [InlineData("tell Sara we meet tomorrow at five", false)]
    [InlineData("قول لي الساعة كم", false)]
    public void TheAiLearnsOfTheClockOnlyWhenItIsAskedFor(string words, bool told) =>
        Assert.Equal(told, Prompt.Turn("Discord", Array.Empty<Target>(), words, Array.Empty<string>()).Contains("later daily"));

    [Fact]
    public void AWaitCountsWithACapitalLetterToo() => Assert.Contains("later 120", Prompt.Turn("Discord", Array.Empty<Target>(), "In a second say hey", Array.Empty<string>()));

    /// <summary>The answer can land in a session that never saw the request.</summary>
    [Theory]
    [InlineData("remind me to call my mother", "tomorrow at nine", true)]
    [InlineData("remind me to call my mother", "in ten minutes", true)]
    [InlineData("open the chat", "the second one", false)]
    public void TheAnswerToWhenStillTellsOfTheClock(string request, string answer, bool told) =>
        Assert.Equal(told, Prompt.Turn("Discord", Array.Empty<Target>(), answer, Array.Empty<string>(), asked: ("When?", request)).Contains("later daily"));

    [Fact]
    public void TheAiKnowsWhatIsPlanned() => Assert.Contains("\"Call the garage\" on Sunday 27 December 09:00",
        Prompt.Turn("Discord", Array.Empty<Target>(), "what now", Array.Empty<string>(), planned: new[] { ("Call the garage", "on Sunday 27 December 09:00") }));

    [Fact]
    public void AHandThatWentAndCameBackCountsAgain()
    {
        var held = new Held();
        held.Next(HandSign.Thumb, 0);
        Assert.Equal(HandSign.Thumb, held.Next(HandSign.Thumb, 500));
        held.Next(HandSign.None, 600);
        held.Next(HandSign.Thumb, 1500);
        Assert.Equal(HandSign.Thumb, held.Next(HandSign.Thumb, 2000));
        // Still up 1.7 seconds after a lost picture: not once more.
        held.Next(HandSign.None, 2100);
        held.Next(HandSign.Thumb, 2170);
        Assert.Equal(HandSign.None, held.Next(HandSign.Thumb, 3870));
    }
}
