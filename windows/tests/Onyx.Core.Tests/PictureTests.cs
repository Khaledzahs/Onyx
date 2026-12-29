using Onyx.Core;
using Xunit;

namespace Onyx.Core.Tests;

public class PictureTests
{
    [Theory]
    [InlineData("picture drawing wide \"a cat\"", "drawing", "wide", "a cat")]
    [InlineData("picture photo tall \"a fox in snow\"", "photo", "tall", "a fox in snow")]
    [InlineData("picture drawing \"wide open sea\"", "drawing", "wide", "wide open sea")]
    [InlineData("picture change \"make the sky darker\"", "change", "wide", "make the sky darker")]
    [InlineData("picture Photo square a red car", "photo", "square", "a red car")]
    // As the real AI wrote it in 3 of 16 requests. Onyx gave up on them.
    [InlineData("picture painting wide \"a beautiful cat, oil painting\"", "photo", "wide", "a beautiful cat, oil painting")]
    [InlineData("picture anime tall \"a cat\"", "photo", "tall", "a cat, anime")]
    public void ReadsAPictureLine(string line, string kind, string shape, string text) => Assert.Equal(new Step.Picture(kind, shape, text), Step.Parse(line));

    [Theory]
    [InlineData("picture")]
    [InlineData("picture drawing")]
    [InlineData("picture poster wide \"a cat\"")]
    [InlineData("picture painting of a cat")]
    [InlineData("picture drawing wide")]
    [InlineData("picture drawing wide \"\"")]
    public void ABrokenPictureLineIsNoStep(string line) => Assert.Null(Step.Parse(line));

    [Fact]
    public void ThePromptTeachesThePictureStep()
    {
        var p = Prompt.System();
        foreach (var line in new[] { "picture drawing wide \"...\"", "picture photo wide \"...\"", "picture change \"make the sky darker, keep the rest\"" })
        {
            Assert.Contains(line, p);
            Assert.IsType<Step.Picture>(Step.Parse(line));
        }
        // A photo without a style is asked about, in one step that the engine knows, and the rule against questions leaves room for it.
        Assert.Contains("your only line is ask \"Which style: oil painting, anime, watercolour, 3D or photo? Or shall I choose?\"", p);
        Assert.Contains("unless they leave it to you", p);
        Assert.Contains("Besides the style of a picture, ask", p);
    }
}
