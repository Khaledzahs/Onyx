namespace Onyx.Core.Tests;

/// <summary>Two "voices" that are two tones, and a print that tells how much of each is in a sound.</summary>
public class SameTests
{
    private const int Rate = 16000;
    private static float[] Tone(double hz, double seconds, double level = 0.1) => Enumerable.Range(0, (int)(seconds * Rate)).Select(i => (float)(level * Math.Sin(2 * Math.PI * hz * i / Rate))).ToArray();
    private static float[] Me(double s) => Tone(200, s);
    private static float[] Her(double s) => Tone(500, s);
    private static float[] Still(double s) => new float[(int)(s * Rate)];
    private static float[] All(params float[][] parts) => parts.SelectMany(p => p).ToArray();

    private static double Of(float[] s, double hz)
    {
        double a = 0, b = 0;
        for (var i = 0; i < s.Length; i++) { a += s[i] * Math.Cos(2 * Math.PI * hz * i / Rate); b += s[i] * Math.Sin(2 * Math.PI * hz * i / Rate); }
        return Math.Sqrt(a * a + b * b);
    }
    private static float[]? Print(float[] s) => s.Length < Rate / 10 ? null : Same.Unit(new[] { (float)Of(s, 200), (float)Of(s, 500) });
    private static VoiceKey Key => Same.Learn(All(Me(8), Still(0.5), Me(9)), Rate, Print, DateTime.Now)!;
    private static (Whose, float[]) Judge(float[] s) => Same.Judge(s, Rate, Print, Key);

    [Fact]
    public void TheOwnerIsHeardAsTheyAre()
    {
        var said = All(Still(0.4), Me(1.5), Still(0.4), Me(0.3), Still(0.5));
        var (whose, sound) = Judge(said);
        Assert.Equal(Whose.Owner, whose); Assert.Same(said, sound);
    }

    [Fact]
    public void SomebodyElseIsNot() => Assert.Equal(Whose.Other, Judge(All(Still(0.4), Her(2), Still(0.4), Her(0.3), Still(0.3))).Item1);

    [Fact]
    public void WhatSomebodySaysInBetweenIsLeftOut()
    {
        var said = All(Me(2), Still(0.5), Her(1.5), Still(0.5), Me(1.5));
        var (whose, sound) = Judge(said);
        Assert.Equal(Whose.Owner, whose);
        Assert.True(sound.Skip((int)(2.6 * Rate)).Take((int)(1.3 * Rate)).All(x => x == 0));
        Assert.Equal(said.Take(2 * Rate), sound.Take(2 * Rate));
        Assert.Equal(said.TakeLast(Rate), sound.TakeLast(Rate));
        // What came from the microphone stays as it was.
        Assert.Contains(said.Skip((int)(2.6 * Rate)).Take(Rate), x => x != 0);
    }

    [Fact]
    public void AfterALongTalkOfOthersOnlyTheOwnersWordsStay()
    {
        var (whose, sound) = Judge(All(Her(6), Still(0.5), Her(0.3), Still(0.6), Me(1.5)));
        Assert.Equal(Whose.Owner, whose);
        Assert.True(sound.Take((int)(6.7 * Rate)).All(x => x == 0));
        Assert.Contains(sound.TakeLast(Rate), x => x != 0);
    }

    [Fact]
    public void OneShortWordDoesNotSayThatItIsSomebodyElse()
    {
        Assert.Equal(Whose.Unsure, Judge(All(Still(0.4), Her(0.5), Still(0.4))).Item1);
        Assert.Equal(Whose.Owner, Judge(All(Still(0.4), Me(0.5), Still(0.4))).Item1);
        Assert.Equal(Whose.Other, Judge(All(Still(0.4), Her(0.9), Still(0.4))).Item1);
    }

    [Fact]
    public void SilenceTellsNothing() => Assert.Equal(Whose.Unsure, Judge(Still(1)).Item1);

    [Fact]
    public void TwoVoicesAreNoLesson()
    {
        Assert.Null(Same.Learn(All(Me(8), Still(0.5), Her(8)), Rate, Print, DateTime.Now));
        Assert.Null(Same.Learn(Me(3), Rate, Print, DateTime.Now));
        Assert.InRange(Key.Limit, 0.3, 0.45);
    }

    [Fact]
    public void APartForEachBreath() => Assert.Equal(2, Same.Parts(All(Still(0.3), Me(1), Still(0.1), Me(1), Still(0.6), Me(0.5)), Rate).Count);
}
