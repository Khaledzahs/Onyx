using Onyx.Core;
using Xunit;

namespace Onyx.Core.Tests;

public class MisheardTests
{
    // The dictionary of Windows stands behind this in the app (WindowsCheck --headless ear). Here it is a few words.
    private static readonly HashSet<string> Words = new("open the folder of play click on search for show me please close page file burnt peanut tor mace maze delete sent and dr doctor's s is in go to a with clinic calendar power shell".Split(' '), StringComparer.OrdinalIgnoreCase);

    private static Known Of(params string[] names) { var k = new Known(); foreach (var n in names) k.Add(n); return k; }
    private static string Repair(Known known, string said, string[]? apps = null, string[]? doctors = null) => new Misheard(known, apps ?? [], Words.Contains, doctors).Repair(said, out _);

    [Theory]
    [InlineData("open the folder of Torvenco", "open the folder of Torvenko")]
    [InlineData("open the folder of tor venco please", "open the folder of Torvenko please")]
    [InlineData("open Torvenco's folder", "open Torvenko's folder")]
    [InlineData("open Spotifi", "open Spotify")]
    public void ANameThatOnlyOneFitsIsPutRight(string said, string right) =>
        Assert.Equal(right, Repair(Of("Torvenko", "BurntPeanut"), said, ["Spotify"]));

    [Theory]
    [InlineData("open the mace folder")]            // a real word, though Maiz is on the list
    [InlineData("open the folder of Omar")]         // a person's own name
    [InlineData("open the folder of Torvenko")]     // right already
    [InlineData("play burnt peanut")]               // two real words
    [InlineData("open the folder of TVK")]          // letters read out
    [InlineData("open ملف")]
    public void AnythingElseStays(string said) => Assert.Equal(said, Repair(Of("Maiz", "Torvenko", "Amar", "Tavik", "BurntPeanut"), said));

    [Theory]
    [InlineData("text Torvenco that I'm late")]
    [InlineData("call Torvenco")]
    [InlineData("open the chat with Torvenco")]
    [InlineData("send the file to Torvenco")]
    [InlineData("delete the folder of Torvenco")]
    [InlineData("tell tor venco hello")]
    public void WhoGetsAMessageAndWhatGoesForGoodStaysAsItWasHeard(string said)
    {
        var known = Of("Torvenko");
        Assert.Equal(said, Repair(known, said));
        known.Learn("Torvenko", "torvenco"); known.Learn("Torvenko", "tor venco");
        Assert.Equal(said, Repair(known, said));
    }

    [Fact]
    public void AnAppThatRunsCommandsIsNeverPutIntoTheirWords()
    {
        Assert.Equal("open Powershel", Repair(Of("PowerShell"), "open Powershel", ["PowerShell"]));
        Assert.Equal("open Bitwardin", Repair(new Known(), "open Bitwardin", ["Bitwarden"]));
    }

    [Fact]
    public void ADoctorCountsOnlyWhereTheWordsAreAboutADoctor()
    {
        Assert.Equal("open the page of doctor Velmora", Repair(new Known(), "open the page of doctor Velmorra", doctors: ["Velmora Quist"]));
        Assert.Equal("open the page of Velmorra", Repair(new Known(), "open the page of Velmorra", doctors: ["Velmora Quist"]));
    }

    [Fact]
    public void WhatACorrectionTaughtIsPutRightUnlessItIsAllRealWordsOrTwoNames()
    {
        var known = Of("Torvenko");
        known.Learn("Torvenko", "dorfenka"); known.Learn("Torvenko", "table center");
        Assert.Equal("open Torvenko", Repair(known, "open Dorfenka"));
        Words.UnionWith(["table", "center"]);
        Assert.Equal("open table center", Repair(known, "open table center"));
        known.Set(known.All.Append(new KnownName("Quillby") { Misheard = ["dorfenka"] }));
        Assert.Equal("open Dorfenka", Repair(known, "open Dorfenka"));
    }

    /// <summary>For every pair of names that one wrong spelling could be: never either of the two.</summary>
    [Fact]
    public void TwoNamesThatFitAreNeverChosenBetween()
    {
        string[] names = ["Torvenko", "Torvenka", "Tarvenko", "Velmora", "Velmura", "Quilby", "Quillbi", "Zandrik", "Zandrek", "Mirelda", "Marelda"];
        var pairs = 0;
        foreach (var a in names)
            foreach (var b in names.Where(n => n != a))
                foreach (var wrong in names.SelectMany(n => new[] { n, n + "e", n[..^1] + "e", n[..^1], n.Replace('k', 'c').Replace("ll", "l") }).Where(w => Sees.Sounds(w, a) && Sees.Sounds(w, b)))
                {
                    pairs++;
                    var said = "open the folder of " + wrong;
                    var put = Repair(Of(a, b), said);
                    if (!new[] { a, b }.Contains(wrong)) Assert.Equal(said, put);
                }
        Assert.True(pairs > 20, pairs + " pairs");
    }
}
