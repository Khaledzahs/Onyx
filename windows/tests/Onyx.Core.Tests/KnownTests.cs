namespace Onyx.Core.Tests;

/// <summary>The one list of the owner's names. Every name here is made up.</summary>
public class KnownTests
{
    private static Known With(params string[] names) { var k = new Known(); foreach (var n in names) k.Add(n); return k; }

    [Fact]
    public void ANameIsKeptOnceAndFoundByAllItsWords()
    {
        var k = With("Torvenko");
        Assert.False(k.Add(" torvenko "));
        Assert.False(k.Add("  "));
        Assert.True(k.Call("Torvenko", "Habibi"));
        Assert.True(k.Learn("torvenko", "Tor venco"));
        foreach (var said in new[] { "TORVENKO", "habibi", "tor venco" }) Assert.Equal("Torvenko", Assert.Single(k.Find(said)).Name);
        Assert.Empty(k.Find("tor"));
        Assert.Empty(k.Find("?"));
    }

    [Fact]
    public void ANewNameComesWithWhatItIsCalled()
    {
        var k = With();
        Assert.True(k.Call("Torvenko", "Habibi"));
        Assert.Equal("Torvenko", Assert.Single(k.All).Name);
    }

    [Fact]
    public void TwoWithOneNicknameAreBothFound()
    {
        var k = With();
        k.Call("Torvenko", "Habibi"); k.Call("Lisbrand", "Habibi");
        Assert.Equal(2, k.Find("habibi").Count);
    }

    [Fact]
    public void NobodyIsLearntForSomebodyElse()
    {
        var k = With("Ammar", "Torvenko", "Torvenka");
        Assert.False(k.Learn("Ammar", "Omar"));
        Assert.False(k.Learn("Torvenko", "Torvenka"));
        k.Call("Torvenka", "Boss");
        Assert.False(k.Learn("Torvenko", "boss"));
        Assert.False(k.Change("Torvenko", new("torvenka")));
        Assert.All(k.All, n => Assert.Empty(n.Misheard));
    }

    [Fact]
    public void EveryChangeTellsAndCanBeTakenBack()
    {
        var k = With("Torvenko", "Lisbrand");
        k.Learn("Lisbrand", "list brand");
        var told = 0;
        k.Changed += () => told++;
        var (before, names) = (k.All, k.Names);
        Assert.True(k.Change("Lisbrand", k.All[1] with { Misheard = [] }));
        Assert.Same(names, k.Names);
        Assert.True(k.Remove("Lisbrand"));
        Assert.False(k.Remove("Lisbrand"));
        Assert.Equal(["Torvenko"], k.Names);
        k.Set(before);
        Assert.Equal("Lisbrand", Assert.Single(k.Find("list brand")).Name);
        Assert.Equal(3, told);
    }

    private static readonly HashSet<string> Real = new("my car is in the garage friend tuesday birthday on table best doctor blue meeting at five kuwait".Split(' '), StringComparer.OrdinalIgnoreCase);

    [Theory]
    [InlineData("Habibi is Torvenko, always remember that", "Habibi", "Torvenko")]
    [InlineData("Remember that Habibi is Torvenko.", "Habibi", "Torvenko")]
    [InlineData("remember, my best friend is Torvenko", "my best friend", "Torvenko")]
    [InlineData("when I say boss I mean Khaled", "boss", "Khaled")]
    [InlineData("remember that my manager is Sara", "my manager", "Sara")]
    [InlineData("تذكر ان حبيبي هو خالد", "حبيبي", "خالد")]
    [InlineData("لما اقول حبيبي اقصد خالد", "حبيبي", "خالد")]
    public void WhatElseSomebodyIsCalledIsUnderstood(string said, string called, string name) => Assert.Equal((called, name), Naming.Of(said, new Known(), Real.Contains));

    [Theory]
    [InlineData("Habibi is Torvenko")]                              // no wish that it lasts
    [InlineData("remember that my car is in the garage")]           // a fact, for the AI
    [InlineData("remember that my birthday is on Tuesday")]
    [InlineData("remember that he is Torvenko")]
    [InlineData("when I say him I mean Torvenko")]                   // the next "him" is somebody else
    [InlineData("whenever I say her, I mean Torvenko")]
    [InlineData("when I say them I mean Torvenko")]
    [InlineData("لما اقول هم اقصد Torvenko")]
    [InlineData("remember that Omar is Khaled")]                    // never one person's name for another's
    [InlineData("remember that Quilby is Torvenko")]
    [InlineData("remember my password is Torvenko")]
    [InlineData("remember that the meeting is at five")]
    [InlineData("remember that my bank is Zorvia")]                 // of a thing it is a fact
    [InlineData("remember that the wifi is Zorvia")]
    public void AnythingElseIsForTheAI(string said)
    {
        var k = new Known(); k.Add("Quilby");
        Assert.Null(Naming.Of(said, k, Real.Contains));
    }

    [Fact]
    public void ANicknameStandsForOnePersonOrForNobody()
    {
        var k = new Known();
        k.Call("Torvenko", "Habibi"); k.Learn("Torvenko", "table center");
        Assert.Equal("tell Torvenko I'm late", k.Named("tell Habibi I'm late"));
        // Heard so before is a guess, and no name.
        Assert.Equal("tell table center hello", k.Named("tell table center hello"));
        k.Call("Quilby", "Habibi");
        Assert.Equal("tell Habibi I'm late", k.Named("tell Habibi I'm late"));
        Assert.Equal("\"habibi\" may be \"Torvenko\" or \"Quilby\": ask which", k.In("tell habibi I'm late").Select(x => Known.Line(x.Words, x.Who)).Single());
    }

    [Fact]
    public void ARuleOfBeforeIsReadWithTheNamesAndTwoPeopleStayTwo()
    {
        var k = new Known(); k.Call("Torvenko", "Boss");
        var all = k.And([("Habibi", "Quilby"), ("boss", "Maiz"), ("Chief", "torvenko")]);
        Assert.Equal("tell Quilby hello", all.Named("tell habibi hello"));
        Assert.Equal("tell Boss hello", all.Named("tell Boss hello"));
        Assert.Equal("tell Torvenko hello", all.Named("tell the chief hello").Replace("the ", ""));
        // In a chat that is named so itself the word is that name.
        Assert.Equal("tell Habibi hello", all.Named("tell Habibi hello", w => w == "Habibi"));
        Assert.Equal(["Torvenko"], k.Names);
        // A full list leaves nobody out.
        k.Set(Enumerable.Range(0, Known.Most).Select(i => new KnownName("Name" + i) { Called = i == 7 ? ["Habibi"] : [] }));
        Assert.Equal(2, k.And([("Habibi", "Quilby")]).Find("habibi").Count);
    }

    [Theory]
    [InlineData("forget that Habibi is Torvenko", "Habibi")]
    [InlineData("Please forget habibi is torvenko.", "Habibi")]
    [InlineData("انسى ان حبيبي هو خالد", "حبيبي")]
    [InlineData("forget that Habibi is Quilby", null)]
    [InlineData("forget that Torvenko is late", null)]
    [InlineData("Habibi is Torvenko", null)]
    public void ANicknameIsForgottenOnlyForThePersonThatIsNamed(string said, string? called)
    {
        var k = new Known(); k.Call("Torvenko", "Habibi"); k.Call("خالد", "حبيبي"); k.Add("Quilby");
        Assert.Equal(called, Naming.Gone(said, k)?.Called);
    }

    [Fact]
    public void ForManyChatsTheNicknamesAreTheSameAsForEach()
    {
        var k = new Known(); k.Call("Torvenko", "Habibi"); k.Call("Quilby", "Boss"); k.Call("Maiz", "Chief"); k.Call("Kestrin", "Chief"); k.Learn("Torvenko", "table center");
        k.Call("Quilby", "table center"); k.Call("Zorvia", "Maiz");
        Assert.Equal(k.All.SelectMany(n => n.Called).Where(c => k.Find(c).Count > 1), k.Shared());
        Assert.Equal(["Chief", "Chief", "Maiz", "table center"], k.Shared().Order());
        var named = k.Namer("tell Habibi and the boss that chief met habibi at the table center");
        Assert.Equal("tell Torvenko and the Quilby that chief met Torvenko at the table center", named(null));
        Assert.Equal("tell Habibi and the Quilby that chief met habibi at the table center", named(w => Known.Same(w, "habibi")));
        Assert.Equal("tell Torvenko and the boss that chief met Torvenko at the table center", named(w => w == "boss"));
        Assert.Equal("tell Torvenko and the Quilby that chief met Torvenko at the table center", named(_ => false));
    }

    [Fact]
    public void ANicknameInArabicMayHaveToBeforeIt()
    {
        var k = new Known(); k.Call("خالد", "حبيبي");
        Assert.Equal("ارسل لخالد اني بتأخر", k.Named("ارسل لحبيبي اني بتأخر"));
    }
}
