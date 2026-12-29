namespace Onyx.Core.Tests;

/// <summary>What is spoken, and in which words.</summary>
public class VoiceTests
{
    [Theory]
    [InlineData("What time is my next meeting?")]
    [InlineData("whats the weather")]
    [InlineData("Hey, so how many unread emails do I have")]
    [InlineData("Can you hear me?")]
    [InlineData("can you tell me who wrote last")]
    [InlineData("Could you please read this to me?")]
    [InlineData("Did Maiz reply?")]
    [InlineData("Do I have anything tomorrow")]
    [InlineData("When is the doctor coming")]
    [InlineData("tell me the score")]
    [InlineData("Summarize this page.")]
    [InlineData("check if Omar is online")]
    [InlineData("What should I reply to him?")]
    [InlineData("On Discord, did he write back?")]
    [InlineData("Did you send it?")]
    [InlineData("How do I share my screen?")]
    [InlineData("Tell me, did he text back?")]
    [InlineData("Maiz is online?")]
    [InlineData("What is better, email or phone?")]
    [InlineData("What is his name, email and phone number?")]
    [InlineData("Read me the title, message and date")]
    [InlineData("متى الاجتماع؟")]
    [InlineData("كم الساعة")]
    public void AQuestionGetsASpokenAnswer(string request) => Assert.True(Spoken.Asks(request));

    [Theory]
    [InlineData("Open Discord and tell Maiz I am late")]
    [InlineData("Can you open Discord?")]
    [InlineData("Could you please send this to Maiz?")]
    [InlineData("Would you close this tab?")]
    [InlineData("Read this and reply to him that I agree")]
    [InlineData("Do it")]
    [InlineData("Do this again")]
    [InlineData("When you are done, close Discord")]
    [InlineData("Tell Maiz he can come")]
    [InlineData("Tell Maiz, are you coming tonight?")]
    [InlineData("Ask Maiz if he is coming tonight?")]
    [InlineData("Text Omar: where are you?")]
    [InlineData("Send Maiz how are you?")]
    [InlineData("Reply to him, when can we meet?")]
    [InlineData("Where are you, send that to Maiz")]
    [InlineData("ارسل لمايز: وينك؟")]
    [InlineData("Open Discord?")]
    [InlineData("افتح ديسكورد؟")]
    [InlineData("the second one")]
    [InlineData("scroll down")]
    [InlineData("افتح ديسكورد")]
    [InlineData("")]
    public void ACommandDoesNot(string request) => Assert.False(Spoken.Asks(request));

    [Theory]
    [InlineData("Tell Maiz I am late", true)]
    [InlineData("Can you send it to Maiz?", true)]
    [InlineData("Could you open Discord", true)]
    [InlineData("the second one", false)]
    [InlineData("Khaled", false)]
    [InlineData("the one that Maiz sent me", false)]
    [InlineData("Did you send it?", false)]
    public void WordsAfterAQuestionAnswerItOrOrderSomethingElse(string words, bool orders) => Assert.Equal(orders, Spoken.Orders(words));

    [Theory]
    [InlineData("Maiz or Khaled?", "Maiz or Khaled?")]
    [InlineData("Maiz wrote “see you at *seven*”.", "Maiz wrote see you at seven.")]
    [InlineData("It is Maiz’s file, isn't it?", "It is Maiz’s file, isn't it?")]
    [InlineData("It is in C:\\Users\\ann\\My Files\\march invoice.pdf now.", "It is in march invoice.pdf now.")]
    [InlineData("Saved to \"C:\\Users\\ann\\notes.txt\" and D:\\old.", "Saved to notes.txt and old.")]
    [InlineData("See https://www.example.com/a/b?x=1&y=2. Then ask again.", "See example.com. Then ask again.")]
    [InlineData("It is on github.com/a/b, page 3.5, and and/or is fine.", "It is on github.com, page 3.5, and and/or is fine.")]
    [InlineData("Two lines\nand  more", "Two lines and more")]
    public void QuotesPathsAndLongAddressesAreNotRead(string text, string said) => Assert.Equal((said, "en"), Spoken.For(text));

    [Theory]
    [InlineData("Done", true)]
    [InlineData("Done.", true)]
    [InlineData("OK", true)]
    [InlineData("تم", true)]
    [InlineData("Done. Two are left.", false)]
    [InlineData("Not done: add Sara.", false)]
    [InlineData("Sent.", false)]
    [InlineData("Stopped.", false)]
    public void ABareDoneNeedsNoVoice(string text, bool bare)
    {
        Assert.Equal(bare, Spoken.Bare(text));
        Assert.Equal(bare, Spoken.For(text) is null);
    }

    [Fact]
    public void ALongTextEndsAtASentence()
    {
        string Words(int n) => string.Join(' ', Enumerable.Repeat("word", n));
        foreach (var all in new[] { Words(80), Words(10) + ". " + Words(60) + ".", Words(30) + ". " + Words(30) + "?" }) Assert.Equal(all, Spoken.For(all)!.Value.Words);
        Assert.Equal(Words(50) + ".", Spoken.For(Words(50) + ". " + Words(40) + ".")!.Value.Words);
        // Never in the middle of a sentence, however long it is.
        Assert.Equal(Words(100) + ".", Spoken.For(Words(100) + ". " + Words(10) + ".")!.Value.Words);
        Assert.Equal(Words(100), Spoken.For(Words(100))!.Value.Words);
        // The number of a list is no sentence.
        Assert.Equal(101, Spoken.For("1. " + Words(100))!.Value.Words.Split(' ').Length);
    }

    [Fact]
    public void ArabicNeedsAnArabicVoice()
    {
        Assert.Equal("ar", Spoken.For("الاجتماع الساعة ٣")!.Value.Language);
        Assert.Equal("ar", Spoken.For("3 messages from خالد")!.Value.Language);
        Assert.Equal("en", Spoken.For("3 messages, 12:30")!.Value.Language);
        Assert.Null(Spoken.For(" “…” "));
        Assert.Null(Spoken.For(""));
    }
}
