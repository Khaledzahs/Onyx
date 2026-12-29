using Onyx.Core;

namespace Onyx.Core.Tests;

public class HushTests
{
    [Theory]
    [InlineData("Don't answer me when I talk to my friends", true), InlineData("don't answer me when I'm talking to my friends, please", true), InlineData("Stop talking to me", true), InlineData("okay, stop talking to me please", true)]
    [InlineData("Onyx, stop answering me", true), InlineData("don't talk while I'm in a call", true), InlineData("be quiet when I talk to people", true), InlineData("only answer me when I say your name", true), InlineData("لا تكلمني", true), InlineData("لا ترد علي لما اكلم ربعي", true)]
    [InlineData("don't answer Omar", false), InlineData("don't answer him when he writes", false), InlineData("don't answer any chats", false), InlineData("don't talk to me like that", false), InlineData("stop talking", false), InlineData("stop", false), InlineData("he said stop talking to me", false)]
    [InlineData("don't answer me when I talk to my friends and delete the folder", false), InlineData("don't answer me when I am away, send Omar the file", false), InlineData("don't answer me then open Discord", false), InlineData("why don't you answer me", false), InlineData("answer me when I talk to you", false)]
    public void OnlyAWishForQuietIsOne(string words, bool hushes) => Assert.Equal(hushes, Standing.Hushes(words));

    [Theory]
    [InlineData("you can talk to me again", true), InlineData("Onyx, answer me again", true), InlineData("you can speak again now", true), InlineData("talk to me", false), InlineData("say it again", false), InlineData("don't talk to me again", false)]
    public void ItIsTakenBack(string words, bool speaks) => Assert.Equal(speaks, Standing.Speaks(words));

    [Theory]
    [InlineData("Okay, stop talking because I'm gonna talk to my friend now. Ignore whatever I say.", true), InlineData("ignore me", true), InlineData("Ignore what I'm saying for a bit", true), InlineData("don't listen to me for now", true)]
    [InlineData("I'm going to talk to my friend, ignore everything I say", true), InlineData("Onyx, ignore everything until I say your name", true), InlineData("stop listening to us, we are talking", true), InlineData("تجاهل كلامي الحين", true)]
    [InlineData("stop talking", false), InlineData("I'm gonna talk to my friend now", false), InlineData("ignore the last message", false), InlineData("ignore that and open Steam", false), InlineData("tell Maiz to ignore whatever I say", false)]
    [InlineData("ignore whatever I say and send it", false), InlineData("he said ignore me", false), InlineData("don't ignore me", false), InlineData("ignore what Maiz said", false), InlineData("don't listen to him", false)]
    public void LeaveMeAloneForNow(string words, bool rests) => Assert.Equal(rests, Standing.Rests(words));

    [Fact]
    public void AListIsSaidInShort()
    {
        const string List = "All 30, from previews only. Ada says urgent. Ben wants a test result, Cleo the test prices and timing, Dina another appointment, Edd a booking, Fay some invoices. Gus mentions a visit on the 29th, and someone wants an earlier ear test. Hal and Ida were told to wait for staff. Nothing sent.";
        Assert.Equal("All 30, from previews only. Ada says urgent. Ben wants a test result, Cleo the test prices and timing, Dina another appointment, Edd a booking, Fay some invoices. The rest is on the screen.", Spoken.Brief(List, 30));
        Assert.Null(Spoken.Brief("Six are waiting. Ada says it is urgent.", 30));
        Assert.Null(Spoken.Brief(string.Join(", ", Enumerable.Repeat("one more name", 20)) + ".", 30));
    }

    [Fact]
    public void TheAiHearsOfItInACallOnly()
    {
        static string Turn(Nearby near, params string[] rules) => Prompt.Turn("App", [], "hi", [], rules: rules, nearby: near);
        Assert.Contains("In doubt", Turn(Nearby.Call, Standing.Quieter));
        Assert.DoesNotContain("In doubt", Turn(Nearby.Call, "Be short.") + Turn(Nearby.Quiet, Standing.Quieter));
    }
}

public class EntryTests
{
    [Theory]
    [InlineData("Sign in - Accounts - Edge", true, "Email"), InlineData("Verify it is you", true, "Text"), InlineData("Shop", true, "Verification code"), InlineData("Shop", true, "Enter the 6-digit code"), InlineData("Shop", true, "Code")]
    [InlineData("Shop", true, "Digit 1", "Digit 2", "Digit 3", "Digit 4", "Digit 5", "Digit 6"), InlineData("Shop", true, "", "", "", ""), InlineData("متجر", true, "رمز التحقق")]
    [InlineData("Shop", false, "Search", "Postal code", "Phone"), InlineData("@Maiz - Discord", false, "Message @Maiz"), InlineData("Sign in", false), InlineData("Visual Studio Code", false, "Editor"), InlineData("Order", false, "Name", "Street", "City", "Phone")]
    public void APageThatAsksWhoYouAre(string title, bool entry, params string[] boxes) => Assert.Equal(entry, Recall.Entry(title, boxes));

    [Theory]
    [InlineData("type 4711", true), InlineData("4 7 1 1 0 2", true), InlineData("four, seven, one, one", true), InlineData("اكتب 4711", true), InlineData("look for four lamps", false), InlineData("open 2 tabs", false), InlineData("type hello 4711", false), InlineData("one more", false)]
    public void NothingButDigitsIsNotKept(string words, bool secret) => Assert.Equal(secret, Recall.Secret(words));

    [Theory]
    [InlineData("four seven one one", true), InlineData("4 7 1 1", true), InlineData("maiz at example dot com", true), InlineData("maiz@example.com", true), InlineData("scroll down please", false)]
    public void WhatIsDictated(string words, bool dictates) => Assert.Equal(dictates, Recall.Dictates(words));
}
