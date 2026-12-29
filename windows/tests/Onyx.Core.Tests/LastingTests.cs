namespace Onyx.Core.Tests;

public class LastingTests
{
    [Theory]
    [InlineData("Remember that my car is parked at B2.", "My car is parked at B2")]
    [InlineData("please remember that the clinic closes at nine", "The clinic closes at nine")]
    [InlineData("okay, remember my flight is on the third of January", "My flight is on the third of January")]
    [InlineData("I'm allergic to peanuts, always remember that", "I'm allergic to peanuts")]
    [InlineData("The spare key is with Omar. Always remember that.", "The spare key is with Omar")]
    [InlineData("my sister lives in Dubai, don't forget that", "My sister lives in Dubai")]
    [InlineData("keep in mind that Dina is on leave until Sunday", "Dina is on leave until Sunday")]
    [InlineData("don't forget that I moved to the third floor", "I moved to the third floor")]
    [InlineData("تذكر أن سيارتي في الطابق الثاني", "سيارتي في الطابق الثاني")]
    [InlineData("لا تنسى إن أختي ساكنة في دبي", "أختي ساكنة في دبي")]
    [InlineData("أختي ساكنة في دبي، تذكر هذا", "أختي ساكنة في دبي")]
    public void KeptInTheirOwnWords(string said, string fact) => Assert.Equal(fact, Lasting.Fact(said));

    [Theory]
    // How something is to be done.
    [InlineData("remember that you should always say KD")] [InlineData("remember to call Omar")] [InlineData("always remember to greet them")] [InlineData("remember that from now on we close at nine")] [InlineData("remember never to send without asking")]
    [InlineData("remember that, no names in messages")] [InlineData("تذكر دايما تكتب بالعربي")] [InlineData("remember that prices are always in KD")]
    // Only the talk before says what.
    [InlineData("remember that")] [InlineData("remember this")] [InlineData("always remember that")] [InlineData("remember that he is my friend")] [InlineData("remember that this is my friend")] [InlineData("he is my friend, always remember that")] [InlineData("remember it")]
    // Questions and talk.
    [InlineData("do you remember that my car is parked at B2")] [InlineData("do you remember my car?")] [InlineData("I remember that my car was red")] [InlineData("remember when we went to Dubai")] [InlineData("remember where I parked?")] [InlineData("remember that my car is parked where?")]
    // Something else is wanted too, so the AI does both.
    [InlineData("remember that my car is at B2 and open Spotify")] [InlineData("tell Sara to remember that the clinic is closed")] [InlineData("remember that the clinic is closed and tell Sara")]
    [InlineData("open the calendar")] [InlineData("my car is parked at B2")] [InlineData("")]
    public void NotAFact(string said) => Assert.Null(Lasting.Fact(said));

    [Fact]
    public void AClearOneIsForgotten()
    {
        var facts = new[] { "My car is parked at B2", "I'm allergic to peanuts", "My sister lives in Dubai", "My brother lives in Dubai" };
        Assert.Equal(0, Lasting.Gone("forget that my car is parked at B2", facts));
        Assert.Equal(0, Lasting.Gone("forget where my car is parked", facts));
        Assert.Equal(1, Lasting.Gone("please forget that I'm allergic to peanuts", facts));
        Assert.Equal(2, Lasting.Gone("forget that my sister lives in Dubai", facts));
        // Two fit, none fits, or nothing is named.
        foreach (var no in new[] { "forget who lives in Dubai", "forget the sheet", "forget that", "forget it", "forget about the car park", "delete my car file", "don't forget that my car is parked at B2" }) Assert.Null(Lasting.Gone(no, facts));
    }

    [Fact]
    public void TheListIsShortAndClean()
    {
        Assert.Equal(new[] { "a b", "c" }, Lasting.Clean(new[] { "a\nb", "", "C", "c" }));
        var many = Enumerable.Range(0, 300).Select(i => $"fact number {i}").ToList();
        Assert.Equal(many.Skip(100), Lasting.Clean(many));
    }

    [Fact]
    public void TheAiGetsThemNumberedAfterTheRules()
    {
        Assert.Equal("", Lasting.Lines(Array.Empty<string>(), 3, "x"));
        var two = Lasting.Lines(new[] { "My car is parked at B2", "I'm allergic to peanuts" }, 3, "where is my car");
        Assert.Contains("4 \"My car is parked at B2\"; 5 \"I'm allergic to peanuts\"", two);
        // Of many: the newest, and those that fit.
        var many = Enumerable.Range(0, 100).Select(i => $"Shelf number {i} is green").Prepend("My car is parked at B2").ToList();
        var some = Lasting.Lines(many, 0, "where did I park the car?");
        Assert.Contains("1 \"My car is parked at B2\"", some);
        Assert.Contains("101 \"Shelf number 99 is green\"", some);
        Assert.DoesNotContain("Shelf number 5 ", some);
        Assert.True(some.Length < 2500);
    }

    [Theory]
    [InlineData("my car is parked at B2", "remember that my car is parked at B2 and say hello", true)]
    [InlineData("Say KD instead of KWD.", "remember to say KD instead of KWD", false)]
    [InlineData("The replies are in Arabic", "from now on the replies are in Arabic", false)]
    [InlineData("Habibi is my friend Lina", "remember that Habibi is my friend Lina", false)]
    [InlineData("my manager is Sara", "remember that my manager is Sara", false)]
    [InlineData("my bank is Zorvia", "remember that my bank is Zorvia", true)]
    public void AnOrderOfTheAiStaysARule(string rule, string said, bool fact) => Assert.Equal(fact, Lasting.Fact(rule, new[] { said }) is not null);
}
