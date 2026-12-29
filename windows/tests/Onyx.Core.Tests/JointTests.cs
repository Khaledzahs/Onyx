using Onyx.Core;
using Xunit;

/// <summary>Two wishes in one breath, and sentences that break off.</summary>
public class JointTests
{
    [Theory]
    [InlineData("while you're doing that, tell Omar the car is fixed")]
    [InlineData("while you’re doing that tell Omar the car is fixed")]
    [InlineData("and while you do that, tell Khaled on Discord that it was a great day")]
    [InlineData("ok while you are at it text Dina hi")]
    [InlineData("meanwhile tell Omar the car is fixed")]
    [InlineData("وبنفس الوقت قول لعمر اني متأخر")]
    [InlineData("وانت تسوي هذا قول لعمر اني متأخر")]
    [InlineData("شغل قران وبنفس الوقت خبر عمر اني متأخر")]
    [InlineData("شغل قران وكمان خبر عمر اني متأخر")]
    [InlineData("meanwhile خبر عمر اني متأخر")]
    [InlineData("while you're doing that while you do that, خبر عمر اني متأخر")]
    [InlineData("وبنفس الوقت خبر عمر اني متأخر")]
    public void AMessageBesideAnotherJobMayGoOut(string words) => Assert.True(Asked.ToSend(words));

    [Theory]
    [InlineData("while you're doing that, don't send it")]
    [InlineData("while you're doing that write a reply to Omar and don't send it")]
    [InlineData("while you're doing that open the message from Omar")]
    [InlineData("what did you tell Omar while you were doing that")]
    public void ItAllowsNothingElse(string words) => Assert.False(Asked.ToSend(words));

    [Theory]
    [InlineData("tell Khaled the baby is asleep", "put milk into my Word document, and while you're doing that tell Khaled the baby is asleep", true)]
    [InlineData("tell Khaled the baby is asleep", "tell Maiz I'm late. While you do that, tell Khaled the baby is asleep", true)]
    [InlineData("قول لعمر اني متأخر", "شغل قران على يوتيوب وانت تسوي هذا قول لعمر اني متأخر", true)]
    [InlineData("send it", "make a sheet, and while you're doing that don't send it", false)]
    [InlineData("tell Khaled I quit", "make a sheet, and while you're doing that tell Khaled the baby is asleep", false)]
    public void ThePartIsTheOwnersOwn(string part, string said, bool own) => Assert.Equal(own, Asked.Own(part, said));

    [Theory]
    [InlineData("make a sheet of my trips. Also, tell Noura we are late", "don't tell Noura", "tell Noura we are late")]
    [InlineData("send Huda a message that we won and while you're doing that open Notepad and write roses", "never mind that one", "open Notepad and write roses")]
    [InlineData("tell Omar I'm late, and while you're doing that tell Dina hi", "don't tell Omar", "tell Omar I'm late")]
    [InlineData("play piano on YouTube and at the same time make a sheet of my trips", "cancel the sheet", "make a sheet of my trips")]
    [InlineData("tell Omar to cook and at the same time how long do eggs boil", "stop the last one", "how long do eggs boil")]
    [InlineData("شغل قران على يوتيوب وانت تسوي هذا قول لعمر اني متأخر", "cancel that one", "قول لعمر اني متأخر")]
    [InlineData("tell Omar to cook and at the same time call me", "cancel that one", null)]
    [InlineData("look up the recipe in Obsidian, and I want you to send Huda a message that we won", "cancel that one", "send Huda a message that we won")]
    [InlineData("tell Omar I'm late and I want you to call me", "cancel that one", null)]
    [InlineData("okay and then also, tell Lina we won", "stop that one", null)]
    [InlineData("make me a sheet of my trips and also tell Maiz I'm late and at the same time play Fairuz on YouTube", "cancel the YouTube one", "play Fairuz on YouTube")]
    [InlineData("سوي جدول وبنفس الوقت خبر مايز اني متأخر وبنفس الوقت شغل فيروز على يوتيوب", "cancel the YouTube one", "شغل فيروز على يوتيوب")]
    [InlineData("look up the recipe in Obsidian and while that is running message Dina the shop is closed", "forget the message to Dina", "message Dina the shop is closed")]
    [InlineData("open Notepad and write roses", "cancel that one", null)]
    [InlineData("send Noura a message that the shop is closed and message Dina I'm late", "forget the message to Dina", "message Dina I'm late")]
    [InlineData("tell Omar to cook and tell Dina hi", "don't tell Omar", "tell Omar to cook")]
    [InlineData("tell Omar the shop is closed and send Salem a WhatsApp message that I found the keys", "forget the message to Salem", "send Salem a WhatsApp message that I found the keys")]
    [InlineData("tell Omar that Dina is late and send her the file", "don't tell Omar", null)]
    [InlineData("tell Omar hi and tell Dina hi", "cancel that one", null)]
    [InlineData("tell Omar to buy milk and call me", "cancel that one", null)]
    [InlineData("tell Omar hi. Also, tell Dina hi", "never mind", null)]
    [InlineData("tell Omar hi. Also, tell Dina hi", "also tell Huda", null)]
    public void OneWishIsCalledOff(string request, string words, string? wish) => Assert.Equal(wish, Which.CallsOff(words, request));

    [Theory]
    [InlineData("put milk into Word, and while you're doing that tell Khaled hi", "tell Khaled hi", "put milk into Word")]
    [InlineData("message Omar we are late, and while you're doing that text Dina hi. Also, make me a sheet", "text Dina hi", "message Omar we are late. Also, make me a sheet")]
    [InlineData("play piano and at the same time open Word", "open Word", "play piano")]
    [InlineData("شغل قران وبنفس الوقت افتح وورد", "افتح وورد", "شغل قران")]
    [InlineData("tell Maiz I'm cooking while you're doing that homework and open Word", "open Word", "tell Maiz I'm cooking while you're doing that homework")]
    [InlineData("play piano", "open Word", "play piano")]
    [InlineData("play piano, and while you're doing that I want you to open Word", "open Word", "play piano")]
    public void NothingOfTheJointStays(string words, string part, string rest) => Assert.Equal(rest, Which.Without(words, part));

    [Theory]
    [InlineData("and while you're doing that I want you to", "")]
    [InlineData("And while you’re doing that, I want you to...", "")]
    [InlineData("while you're doing that", "")]
    [InlineData("and also", "")]
    [InlineData("okay and then", "")]
    [InlineData("وبنفس الوقت", "")]
    [InlineData("وانت تسوي هذا ابيك", "")]
    [InlineData("make me a sheet of my plants, and while you're doing that I want you to", "make me a sheet of my plants")]
    [InlineData("play piano on YouTube and at the same time", "play piano on YouTube")]
    [InlineData("شغل قران على يوتيوب وبنفس الوقت", "شغل قران على يوتيوب")]
    [InlineData("tell Omar I am late and then", "tell Omar I am late")]
    [InlineData("make me a sheet of my", "")]
    [InlineData("tell Dina on Discord that", "")]
    [InlineData("open Notepad and write", "")]
    [InlineData("I want you to write", "")]
    [InlineData("write", "")]
    [InlineData("search for", "")]
    [InlineData("okay can you", "")]
    [InlineData("who is on duty and", "who is on duty")]
    [InlineData("open Word and tell Dina that", "open Word")]
    [InlineData("tell Omar to cook and tell Dina that", "")]
    [InlineData("tell Omar I'm late. Also, make me a sheet of my", "tell Omar I'm late")]
    [InlineData("find me a hotel in", "")]
    [InlineData("move this file to", "")]
    [InlineData("why is the sky blue, and make a table of my", "")]
    [InlineData("قول لعمر ان", "")]
    public void ItBreaksOff(string words, string whole) => Assert.Equal((true, whole), (Joint.Open(words), Joint.Whole(words)));

    [Theory]
    [InlineData("tell Maiz I can do that")]
    [InlineData("ok")]
    [InlineData("Okay.")]
    [InlineData("okay please")]
    [InlineData("so")]
    [InlineData("oh")]
    [InlineData("then")]
    [InlineData("okay so")]
    [InlineData("ok then")]
    [InlineData("send")]
    [InlineData("tell Omar see you then")]
    [InlineData("tell Omar I think so")]
    [InlineData("open Word also")]
    [InlineData("play")]
    [InlineData("stop that")]
    [InlineData("tell Omar to wait while you're doing that")]
    [InlineData("what is the plural of the")]
    [InlineData("who are you talking to")]
    [InlineData("open that")]
    [InlineData("zoom in")]
    [InlineData("look it up")]
    [InlineData("find the one I asked for")]
    [InlineData("open Word, and what is it for")]
    [InlineData("tell him")]
    [InlineData("go on")]
    [InlineData("play the first one and the other")]
    [InlineData("what are you doing")]
    [InlineData("show me how to write")]
    [InlineData("افتح يوتيوب")]
    [InlineData("قول لعمر اني متأخر")]
    public void ItIsWhole(string words) => Assert.False(Joint.Open(words));

    [Theory]
    [InlineData("make me a sheet of my", "recipes", true)]
    [InlineData("make me a sheet of my", "tell Omar I'm late", false)]
    [InlineData("and while you're doing that I want you to", "tell Omar I'm late", true)]
    [InlineData("tell Dina that", "I found the keys", true)]
    [InlineData("tell Dina that", "open Spotify", false)]
    [InlineData("tell Dina that", "delete the file", false)]
    [InlineData("open Word and tell Omar that", "play some jazz", false)]
    [InlineData("tell Dina that", "we sent the invoice", true)]
    [InlineData("write", "buy milk and eggs in Word", true)]
    [InlineData("open Notepad and write", "call the bank", true)]
    [InlineData("tell", "open Word", false)]
    [InlineData("tell Dina on Discord that", "the shop is closed and while that is running message Omar we won", true)]
    [InlineData("create a new sheet for my", "recipes وبعدين قول لعمر اني متأخر", true)]
    [InlineData("write", "the river was cold in Notepad, and while you're doing that tell Dina I'm late", true)]
    [InlineData("tell Dina that", "I'll text her tonight", true)]
    [InlineData("tell Dina that", "the message was for Omar", true)]
    [InlineData("قول لعمر ان", "افتح يوتيوب", false)]
    [InlineData("قول لعمر ان", "السيارة جاهزة", true)]
    [InlineData("search for", "lofi", true)]
    public void OnlyItsRestIsJoined(string open, string rest, bool goes) => Assert.Equal(goes, Joint.Goes(open, rest));

    [Fact]
    public void WhatItDoesIsAsked()
    {
        foreach (var s in new[] { "what are you doing", "What are you working on right now?", "so what are you up to", "what's still running?", "وش تسوي الحين", "شنو تسوي؟" }) Assert.True(Which.AsksWhat(s), s);
        foreach (var s in new[] { "what are you doing tomorrow", "what are you doing with the sheet", "ask Omar what are you doing", "what's running in Rome" }) Assert.False(Which.AsksWhat(s), s);
        foreach (var s in new[] { "cancel that one", "never mind that one", "stop the last one" }) Assert.True(Which.StopsLast(s), s);
        foreach (var s in new[] { "cancel that", "stop", "stop the sheet", "stop number one" }) Assert.False(Which.StopsLast(s), s);
        foreach (var s in new[] { "open the calendar", "open Sara's chat", "tell Omar hi" }) Assert.True(Which.Orders(s), s);
        foreach (var s in new[] { "also to Khaled", "send it", "and Omar too", "tell him" }) Assert.False(Which.Orders(s), s);
    }

    [Theory]
    [InlineData("find me a hotel in Rome, and meanwhile play Quran on YouTube")]
    [InlineData("search for a hotel and while you're doing that play jazz on YouTube")]
    public void TwoWishesAreNoSearch(string words) => Assert.Null(new Router().Match(words, 0));

    [Fact]
    public void OneSearchNeedsNoAI() => Assert.NotNull(new Router().Match("search for lofi and jazz on YouTube", 0));
}
