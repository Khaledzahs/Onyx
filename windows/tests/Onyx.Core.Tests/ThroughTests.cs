namespace Onyx.Core.Tests;

// The first two follow the Mac's tests for click 0 "Send" (962e08b). The rest is new: nested names, who a message goes to, and what is in the box.
public class ThroughTests
{
    private static Target T(string role, string label, double x = 0, double y = 0, double w = 0, double h = 0) => new(role, label, null, new RectD(x, y, w, h));

    [Fact]
    public void ControlsOnTheNextScreenAreFoundOnlyByOneClearName()
    {
        Target[] compose = { T("button", "Send"), T("button", "Send Later"), T("field", "To:"), T("field", "Cc:"), T("textarea", "Message Body"), T("password", "Password"), T("window button", "close button") };
        Assert.Equal(0, Later.Find("Send", compose, false));
        Assert.Equal(0, Later.Find("button Send", compose, false));
        Assert.Equal(1, Later.Find("send later", compose, false));
        Assert.Equal(2, Later.Find("To", compose, true));
        Assert.Equal(4, Later.Find("message body", compose, true));
        Assert.Equal(4, Later.Find("Message", compose, true));
        // Text goes only into fields, never a password box by name, and nothing goes to a window button.
        Assert.Null(Later.Find("Send", compose, true));
        Assert.Null(Later.Find("Password", compose, true));
        Assert.Null(Later.Find("close button", compose, false));
        Assert.Null(Later.Find("Subject", compose, true));
        Assert.Null(Later.Find("", compose, false));
        // One letter more or less in a long name, never in a short one, for a box or for a person.
        var menu = new[] { T("menuitem", "Acknowledgement"), T("menuitem", "Booking") };
        Assert.Equal(0, Later.Find("Acknowledgment", menu, false));
        Assert.Null(Later.Find("Acknowledgment", new[] { T("field", "Acknowledgement") }, true));
        Assert.Null(Later.Find("Bookings", menu, false));
        Assert.Null(Later.Find("Alexandria", new[] { T("row", "Alexandra") }, false));
        Assert.Null(Later.Find("Acknowledgment", new[] { menu[0], T("menuitem", "Aknowledgment") }, false));
        // Two controls that both start with the name: the AI looks again.
        Target[] rows = { T("row", "Anna Lee, Dinner"), T("row", "Anna Lee, Lunch"), T("field", "") };
        Assert.Null(Later.Find("Anna Lee", rows, false));
        Assert.Equal(1, Later.Find("Anna Lee, Lunch", rows, false));
        Assert.Null(Later.Find("Message", new[] { T("field", "iMessage") }, true));
        Assert.Null(Later.Find("Maiz", new[] { T("row", "Maiz"), T("row", "Maiz") }, false));
        // A person is no channel and no group: the sign counts for a box, also when it is clicked. A row does not show it.
        Target[] others = { T("row", "Maiz"), T("field", "Message #maiz-fans"), T("field", "Message Maiz Birthday") };
        foreach (var typing in new[] { true, false }) Assert.Null(Later.Find("Message @Maiz", others, typing));
        Assert.Null(Later.Find("Message #maiz", new[] { T("field", "Message @Maiz") }, true));
        Assert.Equal(1, Later.Find("Message #maiz", others, true));
        Assert.Equal(0, Later.Find("Message @Maiz", new[] { T("field", "Message @Maiz 🌙") }, true));
        // Some apps leave the sign out, and then the whole name has to be the same.
        Assert.Equal(0, Later.Find("Message @Maiz", new[] { T("field", "Message Maiz"), T("field", "Message Maiz Birthday") }, true));
        Assert.Null(Later.Find("Message @Maiz", new[] { T("field", "Message #maiz") }, true));
        Assert.Equal(0, Later.Find("@Maiz", others, false));
    }

    [Fact]
    public void AMatchTheOldScreenHadIsNeverUsedBeforeItChanged()
    {
        // "click New Note" then "type 0 Note Body": the old note never gets the text until the screen changed.
        Assert.False(Later.Fresh(old: true, changed: false, typing: true, waited: true, harmless: true));
        Assert.True(Later.Fresh(old: true, changed: true, typing: true, waited: false, harmless: true));
        // A Send the old screen already had is never clicked on an unchanged screen.
        Assert.False(Later.Fresh(old: true, changed: false, typing: false, waited: true, harmless: false));
        // Keypad keys: after a moment on a screen that does not change, not before.
        Assert.True(Later.Fresh(old: true, changed: false, typing: false, waited: true, harmless: true));
        Assert.False(Later.Fresh(old: true, changed: false, typing: false, waited: false, harmless: true));
        Assert.True(Later.Fresh(old: false, changed: false, typing: true, waited: false, harmless: false));
    }

    [Fact]
    public void ANameInsideItsOwnRowCountsOnce()
    {
        var row = T("listitem", "Maiz", 0, 100, 300, 40);
        var link = T("link", "Maiz", 50, 110, 80, 20);
        Assert.Equal(1, Later.Find("Maiz", new[] { row, link }, false));
        Assert.Equal(0, Later.Find("Maiz", new[] { link, row }, false));
        // The same place: the inner one comes later in the list.
        Assert.Equal(1, Later.Find("Maiz", new[] { row, row with { Role = "link" } }, false));
        // Another place, or another name inside it: nobody can tell.
        Assert.Null(Later.Find("Maiz", new[] { row, link with { Rect = new RectD(50, 200, 80, 20) } }, false));
        Assert.Null(Later.Find("Maiz", new[] { T("listitem", "Maiz, hello", 0, 100, 300, 40), T("button", "Maiz, more", 200, 110, 40, 20) }, false));
        // A control without a place is inside nothing.
        Assert.Null(Later.Find("Maiz", new[] { row, T("link", "Maiz") }, false));
    }

    [Theory]
    [InlineData("@Omar - Discord", "@Maiz - Discord", true)]
    [InlineData("(3) @Omar - Discord", "(4) @Omar - Discord", false)]
    [InlineData("WhatsApp", "(1) WhatsApp", false)]
    [InlineData("Step 1 of 3", "Step 2 of 3", true)]
    public void AnUnreadCountIsNoNewTitle(string was, string now, bool renamed) => Assert.Equal(renamed, Later.Renamed(was, now));

    [Theory]
    [InlineData("Message @Maiz", "Maiz")]
    [InlineData("Message @Al-Sayed", "Al-Sayed")]
    [InlineData("مراسلة @مايز", "مايز")]
    [InlineData("Message #general", "#general")]
    [InlineData("Message Maiz Ahmed", "Maiz Ahmed")]
    [InlineData("Message to Maiz", "Maiz")]
    [InlineData("Type a message to Maiz", "Maiz")]
    [InlineData("Reply to Maiz…", "Maiz")]
    [InlineData("Message مايز", "مايز")]
    [InlineData("Message", null)]
    [InlineData("Message…", null)]
    [InlineData("Message Body", null)]
    [InlineData("Message body, press Alt+F10 to exit", null)]
    [InlineData("Message your team", null)]
    [InlineData("Type a message", null)]
    [InlineData("Send a message", null)]
    [InlineData("Reply all", null)]
    [InlineData("Reply to thread", null)]
    [InlineData("Search", null)]
    [InlineData("Subject", null)]
    [InlineData("", null)]
    public void ABoxNamesAPersonOnlyWhenItsLabelIsClear(string label, string? person) => Assert.Equal(person, SendCheck.Person(label));

    [Theory]
    [InlineData("@Maiz - Discord", "Maiz")]
    [InlineData("(3) @Al-Sayed Omar | Discord", "Al-Sayed Omar")]
    [InlineData("Friends - Discord", null)]
    [InlineData("anna@example.com - Outlook", null)]
    [InlineData("WhatsApp", null)]
    public void ATitleNamesAPersonOnlyAfterAnAtSign(string title, string? person) => Assert.Equal(person, SendCheck.Titled(title));

    [Theory]
    [InlineData("Maiz", "Maiz", false)]
    [InlineData("Maiz", "Maiz see you at seven 12:30", false)]
    [InlineData("Maiz", "Unread, Maiz", false)]
    [InlineData("Maiz Ahmed", "Maiz", false)]
    [InlineData("Maiz 🌙", "maiz", false)]
    [InlineData("A very long group name that goes on", "A very long group na", false)]
    [InlineData("Omar", "Maiz", true)]
    [InlineData("Omar", "Maiz see you at seven 12:30", true)]
    // A short name is often a part of a longer one.
    [InlineData("Ali", "Khalid", true)]
    [InlineData("Sara", "Sarah", true)]
    // A channel or a group holds the person's name too. Only a row with all of its own name is the same.
    [InlineData("#maiz-fans", "Maiz", true)]
    [InlineData("#maiz-fans", "maiz-fans", false)]
    [InlineData("Maiz, Khaled", "Maiz", true)]
    [InlineData("Maiz, Khaled", "Maiz, Khaled see you at seven", false)]
    [InlineData("Maiz Ahmed Al-Sayed, Khaled", "Maiz Ahmed Al-Sayed", true)]
    [InlineData("Maiz, Khaled, Omar, Sara, Fahad, Noura, Ali, Hassan, Lama", "Maiz, Khaled, Omar, Sara, Fahad, Noura, Ali, Hassa", false)]
    // A name nobody can compare is no other person.
    [InlineData("🌙", "Maiz", false)]
    [InlineData(null, "Maiz", false)]
    [InlineData("Maiz", null, false)]
    public void OnlyAClearlyOtherNameIsAnotherPerson(string? box, string? meant, bool other) => Assert.Equal(other, SendCheck.Other(box, meant));

    [Fact]
    public void WhoIsMeantComesFromTheNewestStepThatOpenedAChat()
    {
        const string Row = "clicked row \"Maiz see you at seven 12:30\"";
        string? Who(params string[] steps) => SendCheck.Who(steps, new Dictionary<int, string>());
        Assert.Equal("Maiz see you at seven 12:30", Who("opened Discord", Row, "typed \"hi\""));
        Assert.Equal("Khaled", Who(Row, "typed \"hi\"", "clicked listitem \"Khaled\"", "note: \"plan\"", "scrolled 9", "typed \"hi\""));
        // Buttons and boxes are no people, and keys that only edit change no chat.
        Assert.Equal("Maiz see you at seven 12:30", Who(Row, "clicked button \"Close\"", "clicked field \"Type a message\"", "failed, try another way: x", "pressed ctrl+a", "typed \"hi\"", "pressed shift+return"));
        Assert.Equal("Maiz", Who("clicked row \"Khaled\"", "clicked field \"Message @Maiz\"", "typed \"hi\""));
        // Something else may be in front since.
        Assert.Null(Who(Row, "pressed ctrl+k", "typed \"Omar\"", "pressed return", "typed \"hi\""));
        Assert.Null(Who(Row, "opened WhatsApp", "typed \"hi\""));
        Assert.Null(Who(Row, "went back to #3", "typed \"hi\""));
        Assert.Null(Who());
        // The name the plan gave is cleaner than the row, which holds the last message too.
        Assert.Equal("Maiz", SendCheck.Who(new[] { "opened Discord", Row, "typed \"hi\"" }, new Dictionary<int, string> { [1] = "Maiz" }));
        Assert.Equal("Maiz", SendCheck.Who(new[] { "pressed return", "typed \"hi\"" }, new Dictionary<int, string> { [1] = "Message @Maiz" }));
        Assert.Null(SendCheck.Who(new[] { "pressed return", "typed \"hi\"" }, new Dictionary<int, string> { [1] = "Message" }));
        // The box was found by name after the person was, and it names nobody.
        Assert.Equal("Maiz", SendCheck.Who(new[] { Row, "typed \"hi\"" }, new Dictionary<int, string> { [0] = "Maiz", [1] = "Type a message" }));
        // A message that gets a reply and what an upload button opens are no chats. A row after another row always is one: the first may still be open.
        Assert.Null(Who("clicked listitem \"Maiz are you coming\"", "clicked button \"Reply\"", "typed \"yes\""));
        Assert.Equal("Maiz", Who("clicked row \"Maiz\"", "clicked button \"Upload a File or Send Invites\"", "clicked listitem \"Documents\"", "clicked listitem \"report.pdf\"", "clicked button \"Open\"", "typed \"hi\""));
        Assert.Null(Who("clicked menuitem \"Attach files\"", "clicked listitem \"report.pdf\"", "typed \"hi\""));
        Assert.Equal("Maiz", Who("clicked row \"Khaled\"", "clicked button \"Direct Messages\"", "clicked row \"Maiz\"", "typed \"hi\""));
        Assert.Equal("Maiz", Who("clicked button \"Reply\"", "clicked row \"Maiz\"", "typed \"hi\""));
        // A chat can be a link, and a link can also do something.
        Assert.Null(Who("clicked listitem \"Maiz are you coming\"", "clicked link \"Reply\"", "typed \"yes\""));
        Assert.Equal("Maiz", Who("clicked link \"Maiz\"", "clicked link \"Upload a file\"", "clicked listitem \"report.pdf\"", "typed \"hi\""));
        Assert.Equal("Khaled", Who("clicked link \"Maiz sent a photo\"", "clicked link \"Khaled\"", "typed \"hi\""));
        Assert.Null(Who("clicked link \"Trip plans\"", "clicked link \"New chat\"", "typed \"hi\""));
        // In a chat with one person every message begins with a name of the two, so this row was the chat of Maiz.
        string? Reply(string box) => SendCheck.Who(new[] { "clicked row \"Maiz\"", "clicked button \"Reply\"", "typed \"yes\"" }, new Dictionary<int, string>(), box);
        Assert.Equal("Maiz", Reply("Message @Khaled"));
        Assert.Null(Reply("Message #general"));
        Assert.Null(Reply("Message Maiz, Khaled"));
        // A name picked for a mention is in the box. One found with the app's search is not, and it opened a chat.
        string? Held(string box) => SendCheck.Who(new[] { "typed \"hi @Ma\"", "clicked listitem \"Maiz\"", "typed \"hello\"" }, new Dictionary<int, string>(), held: box);
        Assert.Null(Held("hi @Maiz hello"));
        Assert.Equal("Maiz", Held("hello Maiz"));
        // A box that was there before the row was clicked is the old chat's, whatever the AI clicks after it. The same chat may have two names.
        string? Old(string box, int before) => SendCheck.Who(new[] { "clicked row \"Maiz see you\"", $"clicked field \"{box}\"", "typed \"hi\"" }, new Dictionary<int, string>(), box, old: step => step < before);
        Assert.Equal("Maiz see you", Old("Message @Khaled", 1));
        Assert.Equal("Khaled", Old("Message @Khaled", 0));
        Assert.Equal("Maiz", Old("Message @Maiz", 1));
        // The owner may touch the PC or say something, and the row still tells who was meant.
        Assert.Equal("Maiz", Who("clicked row \"Maiz\"", "the owner used the mouse or keyboard; typed 2 of 9 characters of \"hi, hello\"", "typed \", hello\""));
        // It was given for a step that never ran.
        Assert.Equal("Khaled", SendCheck.Who(new[] { "clicked row \"Khaled\"", "typed \"hi\"" }, new Dictionary<int, string> { [0] = "Maiz" }));
    }

    [Fact]
    public void WhatWasTypedComesFromTheSteps()
    {
        IEnumerable<string> Typed(params string[] steps) => SendCheck.Typed(steps).Select(t => t.Text);
        Assert.Equal(new[] { "one", "two" }, Typed("typed \"old\"", "clicked row \"Maiz\"", "typed \"one\"", "pressed shift+return", "typed \"two\""));
        // It still holds after the send was held back, and no longer once it went out.
        Assert.Equal(new[] { "one" }, Typed("typed \"one\"", "failed, try another way: not sent: x"));
        Assert.Empty(Typed("typed \"one\"", "pressed return"));
        Assert.Empty(Typed("typed \"one\"", "clicked button \"Send\""));
        Assert.Empty(Typed("typed \"one\"", "clicked \"Send\" in the picture"));
        // What the AI types again after a failure is not added to the text before it.
        Assert.Equal(new[] { "one" }, Typed("typed \"one\"", "failed, try another way: not sent: x", "typed \"one\""));
        Assert.Empty(Typed("typed 12 of 40 characters"));
        // The owner's hands cut a text short, and the AI typed the rest.
        const string Cut = "the owner used the mouse or keyboard; typed 8 of 12 characters of \"running late\"";
        Assert.Equal(new[] { "running " }, Typed(Cut));
        Assert.Equal(new[] { "running ", "late" }, Typed(Cut, "typed \"late\""));
        Assert.Equal(new[] { "one", "running ", "late" }, Typed("typed \"one\"", Cut, "clicked field \"Message @Maiz\"", "pressed end", "typed \"late\""));
        Assert.Empty(Typed("the owner spoke; typed 0 of 12 characters of \"running late\""));
        Assert.Equal(new(new string('a', 300), false, true), SendCheck.Typed(new[] { "the owner spoke; typed 320 of 340 characters of " + Prompt.Part(new string('a', 340), 300) }).Single());
        // The app finished the name of a mention.
        Assert.Equal(new SendCheck.Piece[] { new("@Ma", false), new("hello") }, SendCheck.Typed(new[] { "typed \"@Ma\"", "clicked listitem \"Maiz\"", "typed \"hello\"" }));
        Assert.Equal(new("@Ma", false), SendCheck.Typed(new[] { "typed \"@Ma\"", "clicked listitem \"Maiz\"" }).Single());
        Assert.Equal(new(new string('a', 300), false), SendCheck.Typed(new[] { "typed " + Prompt.Part(new string('a', 340), 300) }).Single());
    }

    private static string? Wrong(string? value, params string[] steps) => SendCheck.Wrong(value, "Message @Maiz", SendCheck.Typed(steps), mail: false);

    [Theory]
    [InlineData("fix what I wrote and send it", true), InlineData("Onyx, translate this to Arabic", true), InlineData("make it more polite", true), InlineData("please finish my message", true), InlineData("send what I've typed", true)]
    [InlineData("صحح الرسالة وارسلها", true), InlineData("ترجم اللي كتبته", true)]
    [InlineData("I want you to change the text to see you at five", true), InlineData("no you need to delete that", true), InlineData("write see you at five instead of that", true), InlineData("put this instead see you at five", true)]
    [InlineData("tell her I want to change it", false), InlineData("say I will delete that", false), InlineData("write to Omar and ask him to replace it", false), InlineData("write let us meet on Friday instead", false), InlineData("I changed my mind", false)]
    [InlineData("tell Reem I am on my way", false), InlineData("tell Sara to change it", false), InlineData("write to Omar that I will fix this", false), InlineData("draft a message to Fahad", false), InlineData("قول حق ريم اني بالطريق", false)]
    public void WhoWantsTheTextInTheBoxChanged(string words, bool edits) => Assert.Equal(edits, SendCheck.Edits(words));

    [Fact]
    public void HalfAMessageNeverGoesOutHoweverOftenTheAiWasTold()
    {
        static string? Again(string value, params string[] texts) => SendCheck.Wrong(value, "Message @Maiz", SendCheck.Typed(texts.Select(t => $"typed \"{t}\"").ToList()), mail: false, told: true);
        const string Lift = "the lift is broken again";
        Assert.Equal("the app kept only the beginning of the text: \"the lift is\"", Again("the lift is", Lift));
        Assert.StartsWith("the app kept only", Again("the lift is", Lift, Lift));
        Assert.StartsWith("the app kept only", Again("great 😄 see", "great :D see you"));
        // A shorter text that the AI typed anew is all there.
        Assert.Null(Again("the lift is", Lift, "the lift is"));
        Assert.Null(Again("the lift\nis “broken” again 🙂", "the lift is 'broken' again :)"));
        foreach (var smiley in new[] { ":D", ";P", "xD", "<3", ":fire:" })
        {
            Assert.Null(Again("see you 😄", "see you " + smiley));
            Assert.Null(Again("see you", "see you " + smiley));
        }
        // The steps keep three hundred characters of a long text, the engine all of it.
        var text = string.Concat(Enumerable.Repeat("0123456789", 40));
        string? Long(string value) => SendCheck.Wrong(value, "Message @Maiz", SendCheck.Typed(new[] { "typed " + Prompt.Part(text, 300) }), mail: false, told: true, all: text);
        Assert.StartsWith("the app kept only", Long(text[..350]));
        Assert.Null(Long(text));
    }

    [Fact]
    public void TheBoxMustHoldWhatWasTypedAndNothingElse()
    {
        Assert.Null(Wrong("running late", "typed \"running late\""));
        // Editors turn ":)" into a picture and quotes into round ones, and end with a line break.
        Assert.Null(Wrong("I'm late “now” 🙂\n", "typed \"I'm late 'now' :)\""));
        Assert.Null(Wrong("one\ntwo", "typed \"one\"", "pressed shift+return", "typed \"two\""));
        Assert.Null(Wrong("to two", "typed \"anna\"", "typed \"to two\""));
        // The owner's hands cut it short. The rest alone is in another box.
        const string Cut = "the owner used the mouse or keyboard; typed 8 of 12 characters of \"running late\"";
        Assert.Null(Wrong("running late", Cut, "typed \"late\""));
        Assert.Null(Wrong("running late", Cut, "typed \"running late\""));
        Assert.Equal("the box holds \"late\", not what was typed", Wrong("late", Cut, "typed \"late\""));
        Assert.NotNull(SendCheck.Wrong("late", "Message @Maiz", SendCheck.Typed(new[] { Cut, "typed \"late\"" }), mail: false, told: true));
        Assert.Equal("the box already holds other text: \"old draftrunning late\"", Wrong("old draftrunning late", "typed \"running late\""));
        Assert.Equal("the box already holds other text: \"old draft👍\"", Wrong("old draft👍", "typed \"👍\""));
        // Typed again on top of the first try.
        Assert.StartsWith("the box already holds other text", Wrong("running laterunning late", "typed \"running late\"", "failed, try another way: x", "typed \"running late\""));
        Assert.Equal("the box holds \"runing late\", not what was typed", Wrong("runing late", "typed \"running late\""));
        // The AI was told and still wants it out: a smiley or a corrected word is fine, a draft never is.
        string? Again(string value) => SendCheck.Wrong(value, "Message @Maiz", SendCheck.Typed(new[] { "typed \"running late\"" }), mail: false, told: true);
        Assert.Null(Again("runing late"));
        Assert.StartsWith("the box already holds other text", Again("old draftrunning late"));
        // Nothing was typed in this request, so the text is the owner's own.
        Assert.Null(Wrong("call me"));
        // Nothing to read.
        Assert.Null(Wrong(null, "typed \"running late\""));
        // A long text is remembered in part.
        var text = string.Concat(Enumerable.Repeat("0123456789", 34));
        var step = "typed " + Prompt.Part(text, 300);
        Assert.Null(Wrong(text, step));
        Assert.StartsWith("the box already holds other text", Wrong("old " + text, step));
        // A mail ends with a signature or the mail it answers.
        Assert.Null(SendCheck.Wrong("hello\n\nBest regards", "Body", SendCheck.Typed(new[] { "typed \"hello\"" }), mail: true));
        Assert.NotNull(SendCheck.Wrong("helo\n\nBest regards", "Body", SendCheck.Typed(new[] { "typed \"hello\"" }), mail: true));
    }

    [Theory]
    [InlineData("running late and I bring food", " and I bring food", true)]
    [InlineData("Running late!", "!", true)]
    [InlineData("running late\nand I bring food", "and I bring food", true)]
    // Glued together it is no sentence, so the AI did not know of the first text.
    [InlineData("running latedinner is ready", "dinner is ready", false)]
    [InlineData("old words running late and I bring food", " and I bring food", false)]
    public void TextOfTheLastRequestIsNoOldDraftWhenThisOneGoesOnFromIt(string value, string added, bool fine)
    {
        var (before, typed) = (SendCheck.Typed(new[] { "typed \"running late\"" }), SendCheck.Typed(new[] { $"typed \"{added}\"" }));
        Assert.Equal(fine, SendCheck.Wrong(value, "Message @Maiz", typed, mail: false, before: before) is null);
        Assert.NotNull(SendCheck.Wrong(value, "Message @Maiz", typed, mail: false));
    }

    [Theory]
    [InlineData("Maiz see you 12:30", "Maiz hi 12:31", true)]
    [InlineData("Unread, Maiz", "Maiz", true)]
    // Nobody can tell which chat one of them was.
    [InlineData(null, "Maiz", true)]
    [InlineData("Maiz see you 12:30", "Khaled see you 12:30", false)]
    public void TheSameWordsAreTheSameMessageUnlessTheyGoToAnother(string? was, string? now, bool again)
    {
        Assert.Equal(again, SendCheck.Again((was, "hi"), (now, "Hi ")));
        Assert.Equal(again, SendCheck.Again((was, "👍"), (now, "👍")));
        Assert.False(SendCheck.Again((was, "hi"), (now, "hi there")));
        Assert.False(SendCheck.Again((was, ""), (now, "")));
    }

    [Fact]
    public void AMailIsKnownByItsBoxes()
    {
        Target[] mail = { T("field", "To"), T("field", "Subject"), T("textarea", "Body") };
        Assert.True(SendCheck.Mail("Body", mail));
        Assert.True(SendCheck.Mail("Message Body", Array.Empty<Target>()));
        Assert.True(SendCheck.Mail("", mail));
        Assert.False(SendCheck.Mail("Message @Maiz", new[] { T("row", "To do"), T("field", "Message @Maiz") }));
    }

    [Theory]
    [InlineData("", "Message @Maiz", true)]
    [InlineData("\n", "Message @Maiz", true)]
    [InlineData("\uFEFF", "Message @Maiz", true)]
    [InlineData("Message @Maiz", "Message @Maiz", true)]
    [InlineData("Message @Maiz\n", "Message @Maiz", true)]
    [InlineData("hi", "Message @Maiz", false)]
    [InlineData("👍", "", false)]
    [InlineData("👍", "Message @Maiz", false)]
    public void AnEmptyBoxMayReadAsItsLabel(string value, string label, bool empty) => Assert.Equal(empty, SendCheck.Empty(value, label));

    [Theory]
    [InlineData("Maiz see you at seven 12:30", "button", "Maiz", true)]
    [InlineData("Maiz Ahmed", "button", "Maiz Ahmed", true)]
    // The row itself, somebody else, a word of the last message, and a control that is no name.
    [InlineData("Maiz see you at seven 12:30", "row", "Maiz", false)]
    [InlineData("Maiz see you at seven 12:30", "button", "Khaled", false)]
    [InlineData("Maiz see you at seven 12:30", "button", "Seven", false)]
    [InlineData("Maizoon", "button", "Maiz", false)]
    [InlineData("Maiz", "button", "...", false)]
    public void TheNameAboveTheChatShowsThatItOpened(string row, string role, string label, bool opened)
    {
        var was = new Target[] { new("row", row), new("field", "Type a message") };
        var now = was.Append(new Target(role, label)).ToArray();
        Assert.Equal(opened, SendCheck.Opened(row, was, now, waited: false));
        // It was there before the click, so either the chat was open already or the app has not changed yet.
        Assert.False(SendCheck.Opened(row, now, now, waited: false));
        Assert.Equal(opened, SendCheck.Opened(row, now, now, waited: true));
        Assert.False(SendCheck.Opened(row, was, was, waited: true));
    }

    [Theory]
    [InlineData("pressed delete", true)]
    [InlineData("clicked button \"Discard\"", true)]
    [InlineData("clicked \"Send\" in the picture", true)]
    [InlineData("the owner used the mouse or keyboard", true)]
    [InlineData("pressed ctrl+a", false)]
    [InlineData("clicked field \"Message @Maiz\"", false)]
    [InlineData("clicked row \"Maiz\"", false)]
    [InlineData("failed, try another way: not sent: the message is still in the box", false)]
    public void ABoxThatWasEmptiedShowsNoSend(string step, bool empties) => Assert.Equal(empties, SendCheck.Empties(step, "Message @Maiz"));

    [Fact]
    public void AnEmptyBoxWithoutANameMayBelongToTheNextChat()
    {
        Assert.True(SendCheck.Empties("clicked row \"Khaled\"", "Type a message"));
        Assert.False(SendCheck.Empties("clicked field \"Type a message\"", "Type a message"));
    }

    [Theory]
    [InlineData("so good 🔥 ", "so good :fire", true)]
    [InlineData("🔥 ", ":fire", true)]
    // A hint of the app, and a text that had no letters.
    [InlineData("Write something", "hi", false)]
    [InlineData("Write something", "👍", false)]
    public void APartOfTheMessageInTheBoxIsNoSend(string now, string was, bool partly) => Assert.Equal(partly, SendCheck.Partly(now, was));

    [Theory]
    [InlineData("running late", "running late", true)]
    [InlineData("running late\n", "running late", true)]
    [InlineData("hi @Maiz ", "hi @Ma", true)]
    [InlineData("👍", "👍", true)]
    [InlineData("", "running late", false)]
    // The empty box reads as its label, and "hi" stands in that name.
    [InlineData("Message @Hisham", "hi", false)]
    [InlineData("Write something", "hi", false)]
    public void TheMessageIsStillThereOnlyWhenTheBoxBeginsWithIt(string now, string was, bool still) => Assert.Equal(still, SendCheck.Still(now, "Message @Hisham", was));
}
