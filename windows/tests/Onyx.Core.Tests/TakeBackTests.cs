using Onyx.Core;
using Xunit;

namespace Onyx.Core.Tests;

public class TakeBackTests
{
    [Theory]
    [InlineData("Undo that.")]
    [InlineData("undo it please")]
    [InlineData("No wait, put it back!")]
    [InlineData("Onyx, bring that back")]
    [InlineData("restore it")]
    [InlineData("رجعها")]
    [InlineData("لا، أرجعه لو سمحت")]
    [InlineData("تراجع عن الحذف")]
    public void The_words_ask_for_what_was_deleted(string said) => Assert.True(TakeBack.Asked(said));

    [Theory]
    [InlineData("undo")]
    [InlineData("undo this")]
    [InlineData("put it back on the shelf")]
    [InlineData("undo that and open Notepad")]
    [InlineData("don't undo that")]
    [InlineData("bring it to the front")]
    [InlineData("رجع الصفحة")]
    [InlineData("")]
    public void Other_words_do_not(string said) => Assert.False(TakeBack.Asked(said));
}
