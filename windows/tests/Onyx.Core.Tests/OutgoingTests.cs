using System.Diagnostics;
using Onyx.Core;
using Xunit;
using Xunit.Abstractions;

namespace Onyx.Core.Tests;

/// <summary>Every secret here is made up.</summary>
public class OutgoingTests(ITestOutputHelper says)
{
    [Theory]
    [InlineData("Remember that my password on Example Center is 90817263", "90817263")]
    [InlineData("my password is Blue-Horse7 and then open the site", "Blue-Horse7")]
    [InlineData("my password is banana", "banana")]
    [InlineData("the password for the wifi at home is purple horse seven", "purple horse seven")]
    [InlineData("password: hunter2", "hunter2")]
    [InlineData("password=hunter2;user=bob", "hunter2")]
    // A short pause in the sentence, as speech recognition writes it.
    [InlineData("my password is, Tiger99", "Tiger99")]
    [InlineData("my password is: Tiger99", "Tiger99")]
    [InlineData("my password is. Tiger99", "Tiger99")]
    [InlineData("my password is... Tiger99 and then open the site", "Tiger99")]
    [InlineData("my password is… Tiger99.", "Tiger99")]
    [InlineData("my password is - Tiger99", "Tiger99")]
    [InlineData("my password is, uh, Tiger99", "Tiger99")]
    [InlineData("my password is um Tiger99", "Tiger99")]
    [InlineData("my password is, it's Tiger99", "Tiger99")]
    [InlineData("my password is, actually, Tiger99", "Tiger99")]
    [InlineData("my password is, okay, Tiger99", "Tiger99")]
    [InlineData("my password is okay, Tiger99", "Tiger99")]
    [InlineData("my password is it's Tiger99", "Tiger99")]
    [InlineData("my password is it's-a-secret", "it's-a-secret")]
    [InlineData("the password is well-known", "well-known")]
    [InlineData("my password is um-Tiger99", "um-Tiger99")]
    [InlineData("my password is, banana", "banana")]
    [InlineData("my password is... blue horse seven", "blue horse seven")]
    [InlineData("my password is: banana", "banana")]
    [InlineData("my password is, \"p w with spaces\" and go on", "p w with spaces")]
    [InlineData("change my password to, Tiger99", "Tiger99")]
    [InlineData("my password, it's Tiger99", "Tiger99")]
    [InlineData("my password, it is Tiger99", "Tiger99")]
    [InlineData("my password... Tiger99", "Tiger99")]
    [InlineData("the password for the wifi, Tiger99", "Tiger99")]
    [InlineData("my pin is, 4821", "4821")]
    [InlineData("my pin is, four eight two one", "four eight two one")]
    [InlineData("my pin, 4821", "4821")]
    [InlineData("my pin, it's 4821", "4821")]
    [InlineData("use Tiger99 as my password", "Tiger99")]
    [InlineData("use Tiger99 as the password for the site", "Tiger99")]
    [InlineData("use banana as my password", "banana")]
    [InlineData("كلمة السر، تايقر99", "تايقر99")]
    [InlineData("كلمة السر هي، تايقر99", "تايقر99")]
    [InlineData("DB_PASSWORD=correcthorse", "correcthorse")]
    [InlineData("{\"user\":\"bob\",\"password\":\"p w with spaces\"}", "p w with spaces")]
    [InlineData("{\\\"password\\\": \\\"hunter2\\\"}", "hunter2")]
    [InlineData("the password is actually Tiger99", "Tiger99")]
    [InlineData("the password is the same as Tiger99", "Tiger99")]
    [InlineData("change my password to banana", "banana")]
    [InlineData("the password's Tiger99", "Tiger99")]
    [InlineData("password Tiger99", "Tiger99")]
    [InlineData("the password for the wifi Tiger99", "Tiger99")]
    [InlineData("Tiger99 is my password", "Tiger99")]
    [InlineData("banana is my password", "banana")]
    [InlineData("my PIN is 4821", "4821")]
    [InlineData("the PIN code: 4821", "4821")]
    [InlineData("pin 4821", "4821")]
    [InlineData("my pin is four eight two one", "four eight two one")]
    [InlineData("my pin is 4 8 2 1", "4 8 2 1")]
    [InlineData("the verification code is 482 913", "482 913")]
    [InlineData("the door code is 77120", "77120")]
    [InlineData("API key: zq81kfm3x", "zq81kfm3x")]
    [InlineData("client_secret = 'a8f3kd92'", "a8f3kd92")]
    [InlineData("كلمة المرور هي سر12345", "سر12345")]
    [InlineData("كلمة السر حقي 55443322", "55443322")]
    [InlineData("الباسوورد هو نمر2024", "نمر2024")]
    [InlineData("الرقم السري: ٤٨٢١", "٤٨٢١")]
    [InlineData("use sk-abcdef0123456789abcdef now", "sk-abcdef0123456789abcdef")]
    [InlineData("ghp_abcdefghij0123456789abcdefghij012345", "ghp_abcdefghij0123456789abcdefghij012345")]
    [InlineData("id AKIAABCDEFGHIJKLMNOP end", "AKIAABCDEFGHIJKLMNOP")]
    [InlineData("Authorization: Bearer abcdef0123456789xyz", "abcdef0123456789xyz")]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0In0.c2lnbmF0dXJl", "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0In0.c2lnbmF0dXJl")]
    [InlineData("https://bob:hunter2@example.com/x", "hunter2")]
    [InlineData("https://example.com/x?token=abc123def&b=1", "abc123def")]
    [InlineData("-----BEGIN RSA PRIVATE KEY-----\nMIIabc\nxyz\n-----END RSA PRIVATE KEY-----", "MIIabc")]
    public void ASecretIsTakenOutAndTheRestStays(string text, string secret)
    {
        var clean = Outgoing.Clean(text);
        Assert.DoesNotContain(secret, clean);
        Assert.Contains(Outgoing.Mask, clean);
        Assert.True(Outgoing.Holds(text));
        // A second pass, as a retry makes one, changes nothing more.
        Assert.Equal(clean, Outgoing.Clean(clean));
        if (!text.StartsWith("---", StringComparison.Ordinal)) Assert.Equal(text.Replace(secret, Outgoing.Mask), clean);
    }

    [Theory]
    [InlineData("the password is wrong")]
    [InlineData("the password is okay now")]
    [InlineData("my password is okay thanks")]
    [InlineData("the password is okay, thanks")]
    [InlineData("my pin is okay 2026")]
    [InlineData("the password is, I think, wrong")]
    [InlineData("the password is, apparently, wrong")]
    [InlineData("the password is, however, not saved")]
    [InlineData("the password is: wrong")]
    [InlineData("tell me what my password is, Onyx")]
    [InlineData("tell me what the password is. Thanks")]
    [InlineData("I don't know what the password is. Open the report of 2026")]
    [InlineData("I forgot my password, open Chrome")]
    [InlineData("I forgot my password, it's annoying")]
    [InlineData("the password, it is 12 characters long")]
    [InlineData("I forgot my password. 99887766 is the number of the office")]
    [InlineData("use Chrome as my password manager")]
    [InlineData("use this as my password")]
    [InlineData("it has the same length as my password")]
    [InlineData("reset my password")]
    [InlineData("I forgot my password for Chrome")]
    [InlineData("what is my password")]
    [InlineData("where is the password field")]
    [InlineData("the password field in the settings dialog is empty")]
    [InlineData("my password manager is Bitwarden")]
    [InlineData("the password must be at least 12 characters long")]
    [InlineData("the password is 12 characters long")]
    [InlineData("your password is expired, choose a new one")]
    [InlineData("send the password to Maiz")]
    [InlineData("save the password to Chrome")]
    [InlineData("write an essay on how to keep passwords safe in 2026")]
    [InlineData("open the password report of 2026")]
    [InlineData("I forgot my password and the name is Bob")]
    [InlineData("pin the window to the top")]
    [InlineData("pin Chrome to the taskbar")]
    [InlineData("the secret is to start early")]
    [InlineData("the token is invalid")]
    [InlineData("max tokens: 4096")]
    [InlineData("the error code is 80070005")]
    [InlineData("exit code: 1234")]
    [InlineData("write code that is 2000 lines long")]
    [InlineData("call me on 99887766 at 10:30")]
    [InlineData("set a timer for 25 minutes")]
    [InlineData("Targets:\n1 edit \"Password:\" focused\n2 button \"Sign in\"\n3 text \"Password: ********\"")]
    [InlineData("كلمة المرور غلط")]
    [InlineData("نسيت كلمة السر")]
    [InlineData("افتح يوتيوب وشغل اغنية")]
    [InlineData("open Discord and write to Maiz")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ&t=120")]
    public void OrdinaryTextIsTheSame(string text) => Assert.Same(text, Outgoing.Clean(text));

    /// <summary>What every request begins with speaks of passwords itself, and must arrive as it was written.</summary>
    [Fact]
    public void TheInstructionsOfOnyxAndMegaAreTheSame()
    {
        foreach (var text in new[] { Prompt.Instructions(["Chrome", "Discord", "Password Manager"]), Mega.Instructions(["Maiz"], ["Always answer in English"], default) }) Assert.Same(text, Outgoing.Clean(text));
    }

    [Fact]
    public void AValueIsTakenOutWhereverItStandsAgain()
    {
        var clean = Outgoing.Clean("my password is Tiger99x. Later: type Tiger99x and press Enter");
        Assert.DoesNotContain("Tiger99x", clean);
        Assert.EndsWith("press Enter", clean);
    }

    [Fact]
    public void TheOwnKeyOfTheAppIsTakenOutWhateverItLooksLike() => Assert.Equal($"a {Outgoing.Mask} b", Outgoing.Clean("a plainwords b", "plainwords"));

    [Fact]
    public void OnlyWhatWasMaskedCarriesTheMark()
    {
        Assert.True(Outgoing.Masked(Outgoing.Clean("password: hunter2")));
        Assert.False(Outgoing.Masked("a hidden secret"));
    }
}

/// <summary>Alone, when the others are done: they fill every processor, and this measures time.</summary>
[CollectionDefinition(nameof(Alone), DisableParallelization = true)]
public sealed class Alone;

[Collection(nameof(Alone))]
public sealed class OutgoingTimeTests(ITestOutputHelper says)
{
    /// <summary>It stands in the way of every request, so it may cost next to nothing.</summary>
    [Fact]
    public void ALongTurnTakesNoTime()
    {
        var text = string.Join("\n", Enumerable.Range(0, 800).Select(i => $"{i} button \"Item {i} of the list, the password of 20{i % 100:00} is wrong\""));
        // The best of a few: another program on the PC makes any one of them slower, and nothing makes one faster.
        double Best(string t) => Enumerable.Range(0, 20).Min(_ => { var clock = Stopwatch.StartNew(); Outgoing.Clean(t); return clock.Elapsed.TotalMilliseconds; });
        var plain = string.Join("\n", Enumerable.Range(0, 200).Select(i => $"{i} button \"Item {i} of the list\""));
        var (usual, most) = (Best(plain), Best(text));
        says.WriteLine($"{plain.Length} letters without such words: {usual:0.00} ms");
        says.WriteLine($"{text.Length} letters: {most:0.00} ms");
        Assert.True(most < 40, $"{most:0.0} ms");
    }
}
