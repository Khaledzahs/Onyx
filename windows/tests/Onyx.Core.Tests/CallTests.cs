using Onyx.Core;
using Xunit;

namespace Onyx.Core.Tests;

/// <summary>What the owner's call of 25 December said, and Onyx did not take.</summary>
public class CallTests
{
    [Theory]
    [InlineData("say KD instead of KWD always")]
    [InlineData("Say KD instead of KWD. Always.")]
    [InlineData("remember Habibi is Lina")]
    [InlineData("قول كي دي دايما")]
    public void AlsoALastingWish(string said) => Assert.True(Standing.Wished(said));

    [Theory]
    [InlineData("is he always")]
    [InlineData("you are late as always")]
    [InlineData("do you remember who he is")]
    [InlineData("do you remember Omar is ill")]
    public void StillNone(string said) => Assert.False(Standing.Wished(said));

    [Theory]
    [InlineData("always say KD", "Say KD instead of KWD.")]
    [InlineData("I want you to say KD, not dinar, from now on", "Say KD, not dinar.")]
    public void TwoLettersAreAWordToo(string said, string rule) => Assert.True(Standing.Theirs(rule, new[] { said }));

    [Fact]
    public void LittleWordsBackNoRule() => Assert.False(Standing.Theirs("Send it to us, or to me", new[] { "from now on go to it or tell me" }));

    [Theory]
    [InlineData("Say KD instead of dinar.", "Say dinar instead of KWD.", true)]
    [InlineData("Say KD, not KWD", "Say dinar, not KWD", true)]
    [InlineData("Say dinar instead of KD", "Say KD instead of dinar", true)]
    [InlineData("Never greet with a flower", "Always greet with a flower.", true)]
    [InlineData("Greet with a flower", "Don't greet with a flower", true)]
    [InlineData("Habibi is Sara", "Habibi is Lina", true)]
    [InlineData("قل دينار بدل كي دي", "قل كي دي بدل دينار", true)]
    [InlineData("Never call a doctor by name", "Never call a patient by name", false)]
    [InlineData("Say KD instead of KWD", "Say Sara instead of Sarah", false)]
    [InlineData("Say good morning", "Say goodbye at the end", false)]
    [InlineData("Lina is Sara", "Habibi is Lina", false)]
    [InlineData("Greet with a flower", "Greet with a flower", false)]
    public void ANewRuleTakesThePlaceOfItsOpposite(string rule, string old, bool gone) => Assert.Equal(gone, Standing.Replaces(rule, old));

    [Theory]
    [InlineData("Habibi is Lina.", "Habibi", "Lina")]
    [InlineData("Habibi is my friend Lina Haddad on Discord.", "Habibi", "Lina Haddad")]
    [InlineData("When I say Habibi, I mean Lina", "Habibi", "Lina")]
    [InlineData("Remember that “Habibi” means Lina.", "Habibi", "Lina")]
    [InlineData("حبيبي هو سالم", "حبيبي", "سالم")]
    public void ANickname(string rule, string said, string person) => Assert.Equal((said, person), Standing.Names(rule));

    [Theory]
    [InlineData("The clinic is closed on Friday")]
    [InlineData("Say KD instead of KWD")]
    [InlineData("Never call a patient by name")]
    [InlineData("Dr. Huda is on leave until Monday")]
    [InlineData("My name is not Omar")]
    [InlineData("when I say him I mean Omar")]
    public void NoNickname(string rule) => Assert.Null(Standing.Names(rule));

    [Fact]
    public void ANicknameIsReadAsThePerson()
    {
        var rules = new[] { "Be short.", "Habibi is Lina." };
        Assert.Equal("tell Lina that habibis are nice", Standing.Named("tell habibi that habibis are nice", rules));
        Assert.Equal("tell Omar I am late", Standing.Named("tell Omar I am late", rules));
    }

    [Theory]
    [InlineData("close Notepad, don't save")]
    [InlineData("Close Spotify and the windows tab and Notepad. Don't save anything.")]
    [InlineData("just discard it")]
    [InlineData("no need to save")]
    [InlineData("close it, you don't have to save it")]
    [InlineData("I don't want to save it")]
    [InlineData("do not save")]
    [InlineData("close it without saving")]
    [InlineData("don't bother saving")]
    [InlineData("don't keep it")]
    [InlineData("سكر النوت باد ولا تحفظ")]
    [InlineData("سكره بدون حفظ")]
    [InlineData("سكره بدون ما تحفظ")]
    [InlineData("ما يحتاج تحفظه")]
    public void NotToBeSaved(string said) => Assert.True(Asked.For(Act.Unsaved, new[] { said }));

    [Theory]
    [InlineData("close Notepad")]
    [InlineData("why don't you save it")]
    [InlineData("don't close it, save it")]
    [InlineData("I'm not sure, save it")]
    [InlineData("no, save it")]
    [InlineData("don't forget to save")]
    [InlineData("don't discard it")]
    [InlineData("احفظ الملف")]
    public void NothingSaysThatItIsLost(string said) => Assert.False(Asked.For(Act.Unsaved, new[] { said }));

    [Fact]
    public void TheNewestWordOnSavingCounts() => Assert.False(Asked.For(Act.Unsaved, new[] { "no, save it", "close it, don't save" }));

    [Fact]
    public void NotToSaveDeletesNothing()
    {
        Act? Needs(string label) => (Safety.Check(new Step.Click(1), new Target("button", label), null, "notepad.exe") as Verdict.Needs)?.Act;
        foreach (var label in new[] { "Don't save", "Don’t Save", "Discard", "Discard changes", "Close without saving" }) Assert.Equal(Act.Unsaved, Needs(label));
        foreach (var label in new[] { "Delete", "Discard all 12 files", "Remove", "Empty trash" }) Assert.Equal(Act.Remove, Needs(label));
        Assert.False(Asked.For(Act.Remove, new[] { "close it, don't save" }));
    }

    [Theory]
    [InlineData("close Notepad and Paint, don't save", true)]
    [InlineData("close Notepad without saving and save the letter in Word", false)]
    [InlineData("close Notepad and Paint", false)]
    public void ForAPartOfTheWords(string whole, bool all) => Assert.Equal(all, Asked.NothingSaved(whole));

    [Theory]
    [InlineData("close Notepad", "close Paint and close Notepad, don't save", true)]
    [InlineData("close Paint", "close Paint and close Notepad, discard the changes", true)]
    [InlineData("close Paint", "close Paint and close Notepad, don't save, and tell Omar I'm late", true)]
    [InlineData("سكر Paint", "سكر Paint وسكر Notepad بدون حفظ", true)]
    [InlineData("tell Omar I'm late", "close Notepad, don't save, and tell Omar I'm late", false)]
    [InlineData("open Notepad", "open Notepad and close Paint, don't save", false)]
    [InlineData("close Notepad", "close Paint without saving and close Notepad", false)]
    [InlineData("close Notepad", "close Paint without saving and close Notepad but save it", false)]
    [InlineData("close Notepad", "delete the old drawing and close Notepad", false)]
    [InlineData("close Notepad", "close Paint and close Notepad", false)]
    public void TheEndOfABreathIsForAllThatItCloses(string part, string breath, bool lost) => Assert.Equal(lost, Asked.ShutsUnsaved(part, breath));

    [Theory]
    [InlineData("close Spotify, the windows tab and Notepad, don't save", "spotify|windows tab|notepad")]
    [InlineData("close Paint without saving and close Notepad but save it", "paint|notepad")]
    [InlineData("close it and discard the changes", "it")]
    [InlineData("quit the Word app. Don't save.", "word")]
    [InlineData("سكر النوت باد والرسام بدون حفظ", "نوت باد|رسام")]
    [InlineData("don't save", "")]
    public void WhatIsToBeClosed(string words, string names) => Assert.Equal(names, string.Join("|", Asked.Shuts(words)));

    [Theory]
    [InlineData("forget that rule", true)]
    [InlineData("you don't have to say KD anymore", true)]
    [InlineData("no, always say dinar", true)]
    [InlineData("انسى القاعدة هذي", true)]
    [InlineData("خلاص لا تقول كي دي", true)]
    [InlineData("what does this page say", false)]
    [InlineData("tell Maiz that I'm late", false)]
    [InlineData("افتح ديسكورد", false)]
    public void WhatEndsARule(string words, bool ends) => Assert.Equal(ends, Standing.Ends(words));
}
