using Onyx.Core;
using Xunit;

namespace Onyx.Core.Tests;

public class PronounceTests
{
    /// <summary>As the lines stand in the word list.</summary>
    private static readonly Pronounce Voice = new(new Dictionary<string, string>
    {
        ["the"] = "ðə", ["chat"] = "ʧˈat", ["day"] = "dˈA", ["sent"] = "sˈɛnt", ["caleb"] = "kˈAlɛb", ["it"] = "ɪt", ["point"] = "pˈYnt", ["percent"] = "pəsˈɛnt", ["oh"] = "ˈQ", ["dot"] = "dˈɒt", ["at"] = "at",
        ["zero"] = "0", ["one"] = "1", ["two"] = "2", ["three"] = "3", ["five"] = "5", ["seven"] = "7", ["nine"] = "9", ["twelve"] = "12", ["fourteen"] = "14", ["fifteen"] = "15", ["twenty"] = "20", ["hundred"] = "100", ["thousand"] = "1000",
        ["first"] = "1st", ["second"] = "2nd", ["twentieth"] = "20th", ["a"] = "A", ["i"] = "ˈI", ["p"] = "pˈiː", ["c"] = "sˈiː", ["m"] = "ˈɛm", ["ai"] = "ˈɑːi", ["respond"] = "ɹɪspˈɒnd", ["ok"] = "ˌQkˈA",
    });

    [Theory]
    [InlineData("Sent.", "sˈɛnt.")]
    [InlineData("The chat, a day", "ðə tʃˈat, ɐ dˈeɪ.")]
    [InlineData("SENT IT", "sˈɛnt ɪt.")]
    [InlineData("AI, PC, OK", "ˈeɪ ˈaɪ, pˈiː sˈiː, ˌəʊkˈeɪ.")]
    [InlineData("15 KWD", "15 dˈiːnɑːz.")]
    [InlineData("127", "1 100 ənd 20 7.")]
    [InlineData("1,215", "1 1000 2 100 ənd 15.")]
    [InlineData("1.5%", "1 pˈɔɪnt 5 pəsˈɛnt.")]
    [InlineData("5:14 PM, 5:05, 5:00", "5 14 pˈiː ˈɛm, 5 ˈəʊ 5, 5.")]
    [InlineData("0051", "0 0 5 1.")]
    [InlineData("the 2nd, the 21st, the 20th", "ðə 2nd, ðə 20 1st, ðə 20th.")]
    [InlineData("Caleb's chat", "kˈeɪlɛbz tʃˈat.")]
    [InlineData("respond.io", "ɹɪspˈɒnd dˈɒt ˌaɪ ˈəʊ.")]
    // The list has the word without its ending.
    [InlineData("chats chatted chatting", "tʃˈats tʃˈatɪd tʃˈatɪŋ.")]
    [InlineData("pointed days responded", "pˈɔɪntɪd dˈeɪz ɹɪspˈɒndɪd.")]
    // Names that no list has.
    [InlineData("Maiz", "mˈeɪz.")]
    [InlineData("Reem", "ɹˈiːm.")]
    [InlineData("José", "dʒˈɒs.")]
    // Pictures in a name are not read, and what has only those is silent.
    [InlineData("🧚🏻‍♂️♍️ sent it", "sˈɛnt ɪt.")]
    public void HowItSounds(string text, string sounds) => Assert.Equal(new[] { sounds }, Voice.Sentences(text));

    [Fact]
    public void ALongSentenceIsSaidInPieces()
    {
        var words = string.Join(' ', Enumerable.Repeat("chat", 20));
        var pieces = Voice.Sentences($"the chat, {words}, {words} and a chat, a day.");
        Assert.Equal(3, pieces.Count);
        Assert.True(pieces[0].StartsWith("ðə tʃˈat, ", StringComparison.Ordinal) && pieces[0][^1] == ',' && pieces[1][^1] == ',' && pieces[2] == "ɐ dˈeɪ.", string.Join(" / ", pieces));
    }

    [Fact]
    public void SentenceBySentence()
    {
        Assert.Equal(new[] { "sˈɛnt!", "ðə tʃˈat?", "ɪt." }, Voice.Sentences("Sent! The chat?\nIt…"));
        Assert.Empty(Voice.Sentences("♍️ … — "));
        Assert.Empty(Voice.Sentences(""));
    }
}
