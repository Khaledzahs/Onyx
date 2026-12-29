using Onyx.Core;
using Xunit;

namespace Onyx.Core.Tests;

public class NamedTests
{
    [Theory]
    [InlineData("Discord", "go to discord")]
    [InlineData("Google Chrome", "is it in chrome?")]
    [InlineData("Visual Studio Code", "visual studio code please")]
    [InlineData("Claude", "افتح كلود واكتب مرحبا")]
    [InlineData("Claude", "open cloud")]
    [InlineData("Edge", "Edge")]
    public void TheWordsNameTheApp(string app, string words) => Assert.True(Safety.Named(app, new[] { "what now", words }));

    [Theory]
    [InlineData("Discord", "scroll down")]
    [InlineData("Discord", "that was a discordant song")]
    [InlineData("Visual Studio Code", "a studio with a visual on the desktop")]
    [InlineData("Task Manager", "tell my manager")]
    [InlineData("Paint 3D", "a 3d film")]
    [InlineData("", "anything at all")]
    public void OtherWordsDoNot(string app, string words) => Assert.False(Safety.Named(app, new[] { words }));

    [Fact]
    public void NobodySaidAnything() => Assert.False(Safety.Named("Discord", Array.Empty<string>()));

    /// <summary>What opens without its name, what needs it, and that the name the owner used for it counts too.</summary>
    [Fact]
    public void CheckOpenGivesWhatItGave()
    {
        Assert.IsType<Verdict.Allow>(Safety.CheckOpen("Discord", "Discord.exe", null, new[] { "scroll down" }));
        Assert.Equal("open Windows Terminal", Assert.IsType<Verdict.Needs>(Safety.CheckOpen("Windows Terminal", "wt.exe", null, new[] { "scroll down" })).What);
        Assert.IsType<Verdict.Allow>(Safety.CheckOpen("Windows Terminal", "wt.exe", null, new[] { "scroll down", "open the terminal" }));
        Assert.IsType<Verdict.Needs>(Safety.CheckOpen("Registry Editor", "regedit.exe", null, new[] { "open regedit" }));
        Assert.IsType<Verdict.Allow>(Safety.CheckOpen("Registry Editor", "regedit.exe", "regedit", new[] { "open regedit" }));
    }
}
