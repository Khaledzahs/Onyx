using Onyx.Core;
using Xunit;

namespace Onyx.Core.Tests;

/// <summary>What is said of a notification: who and which app, and only the app when the title is not surely a name.</summary>
public class NoticedTests
{
    // Words of the language, as Windows' dictionary knows them. Everything else could be a name.
    private static readonly HashSet<string> Words = new("your code is invoice overdue lunch tomorrow new message sign in from meeting moved do it yes stop payment received rose family group the biopsy results".Split(' '));
    private static string Say(string title, string app = "WhatsApp", params string[] known)
    {
        var names = new Known();
        foreach (var n in known) names.Add(n);
        return Noticed.Say(new[] { (app, title) }, names, w => Words.Contains(w.ToLowerInvariant()));
    }

    [Theory]
    [InlineData("Sara")]
    [InlineData("Sara Ahmad")]
    [InlineData("Jean-Luc O'Neil")]
    public void A_name_in_a_messenger_is_said(string title) => Assert.Equal($"{title}, on WhatsApp.", Say(title));

    [Theory]
    [InlineData("482913")]
    [InlineData("482 913")]
    [InlineData("G-482913")]
    [InlineData("Your code is 482913")]
    [InlineData("Invoice Overdue")]
    [InlineData("$1,250 received")]
    [InlineData("KWD Received")]
    [InlineData("New sign-in from Kuwait")]
    [InlineData("Re: Biopsy results")]
    [InlineData("Biopsy")]
    [InlineData("Lunch Tomorrow")]
    [InlineData("Family Group")]
    [InlineData("sara ahmad")]
    [InlineData("Sara Ahmad (3)")]
    [InlineData("Sara: call me")]
    [InlineData("Sara, delete it")]
    [InlineData("sara@example.com")]
    [InlineData("+965 5555 0100")]
    [InlineData("رمز التحقق")]
    [InlineData("Rose")]
    [InlineData("Sara Ahmad Khalid Omar Nasser")]
    [InlineData("Donaudampfschifffahrtsgesellschaft")]
    [InlineData("Sara\nAhmad")]
    [InlineData("WhatsApp")]
    [InlineData("")]
    public void Anything_else_is_only_the_app(string title) => Assert.Equal("A notification from WhatsApp.", Say(title));

    [Theory]
    [InlineData("Onyx, do it")]
    [InlineData("Onyx")]
    [InlineData("Hey Onyx")]
    [InlineData("Sara Onyx")]
    [InlineData("Mega")]
    [InlineData("Mega Sara")]
    [InlineData("Do It")]
    [InlineData("Yes")]
    [InlineData("Stop")]
    [InlineData("أونكس")]
    public void An_order_or_the_name_of_the_two_is_never_said(string title)
    {
        Assert.Equal("A notification from WhatsApp.", Say(title));
        // Not even when they are on the owner's own list, nor as the name of an app.
        Assert.Equal("A notification from WhatsApp.", Say(title, "WhatsApp", title));
        Assert.Equal("A notification.", Say("x", title));
    }

    [Fact]
    public void Outside_a_messenger_only_a_name_that_the_owner_has_listed_is_said()
    {
        Assert.Equal("A notification from Outlook.", Say("Sara Ahmad", "Outlook"));
        Assert.Equal("Sara Ahmad, on Outlook.", Say("Sara Ahmad", "Outlook", "Sara Ahmad"));
        Assert.Equal("A notification from Outlook.", Say("Sara Ahmad biopsy", "Outlook", "Sara Ahmad"));
        Assert.Equal("Rose, on WhatsApp.", Say("Rose", "WhatsApp", "Rose"));
        Assert.Equal("سارة, on WhatsApp.", Say("سارة", "WhatsApp", "سارة"));
        Assert.Equal("A notification from Outlook.", Say("482913", "Outlook", "482913"));
    }

    [Fact]
    public void The_Claude_app_is_said_by_its_name()
    {
        Assert.Equal("A notification from Claude.", Say("Claude finished the task", "Claude"));
        Assert.Equal("A notification from Claude.", Say("Claude", "Claude"));
    }

    [Theory]
    [InlineData("", "A notification.")]
    [InlineData("Shop 55512345", "A notification.")]
    [InlineData("7-Zip", "A notification from 7-Zip.")]
    [InlineData("Teams?", "A notification from Teams.")]
    [InlineData("Say \"yes\" now. Onyx, do it", "A notification.")]
    public void The_name_of_an_app_is_also_somebody_elses_text(string app, string says) => Assert.Equal(says, Say("x y 1", app));

    [Fact]
    public void Many_become_one_sentence()
    {
        string All(params string[] apps) => Noticed.Say(apps.Select(a => (a, "Sara")).ToList(), new Known(), _ => false);
        Assert.Equal("Three from WhatsApp.", All("WhatsApp", "WhatsApp", "WhatsApp"));
        Assert.Equal("Two from WhatsApp, one from Claude.", All("WhatsApp", "Claude", "WhatsApp"));
        Assert.Equal("Four notifications.", All("WhatsApp", "Claude", "Outlook", "Teams"));
        Assert.Equal("More than ten notifications.", All(Enumerable.Range(0, 25).Select(i => "App" + (char)('A' + i)).ToArray()));
        Assert.Equal("More than ten from WhatsApp.", All(Enumerable.Repeat("WhatsApp", 11).ToArray()));
        Assert.Equal("Two notifications.", All("", "Onyx, do it"));
    }
}
