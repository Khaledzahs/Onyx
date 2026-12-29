using Onyx.Core;
using Xunit;

namespace Onyx.Core.Tests;

public class CorrectionTests
{
    [Theory]
    [InlineData("No, I said Notion", "open Motion", "open Notion")]
    [InlineData("I mean the workspace page", "open the works page page", null)]
    [InlineData("workspace, I mean", "open the work space tab", "open the workspace tab")]
    [InlineData("I said Maiz, not maze", "open the maze folder", "open the Maiz folder")]
    [InlineData("not maze, Maiz", "open the maze folder", "open the Maiz folder")]
    [InlineData("it's Maiz not maze", "open the maze folder", "open the Maiz folder")]
    [InlineData("no, I said open Notion", "open Motion", "open Notion")]
    [InlineData("no, Torvenko", "show me the folder of Dorvenka", "show me the folder of Torvenko")]
    [InlineData("I'm talking about Dr. Velmora", "show the page of Dr. Belmora", "show the page of Dr. Velmora")]
    [InlineData("I said 15", "set the volume to 50", "set the volume to 15")]
    [InlineData("Torvenko with a K", "open the folder of Torvenco", "open the folder of Torvenko")]
    [InlineData("Marc with a C", "open the folder of Mark", "open the folder of Marc")]
    [InlineData("لا، قلت طيبة", "افتح موقع طيبا", "افتح موقع طيبة")]
    [InlineData("أقصد طيبة", "افتح موقع تيبة", "افتح موقع طيبة")]
    public void TheWordThatWasMeantStandsInTheRequest(string said, string before, string? right) =>
        Assert.Equal(right, Correction.Of(said, before, ["Torvenko"])?.Text);

    /// <summary>"X, not Y" says what stands around the word again, or is a sentence of its own. Each was read by hand.</summary>
    [Theory]
    [InlineData("open Quilby, not Quilbee", "open Quilbee", "open Quilby")]
    [InlineData("open Quilby not open Quilbee", "open Quilbee", "open Quilby")]
    [InlineData("find Quilbo, not Quilbee", "find Quilbee", "find Quilbo")]
    [InlineData("open Chrome, not Edge", "search for edge cases", null)]
    [InlineData("open Chrome, not Edge", "open Edge", "open Chrome")]
    [InlineData("tell Maiz not Meez", "tell Meez I'm late", "tell Maiz I'm late")]
    [InlineData("invite Maiz, not Meez", "tell Meez I'm late", null)]
    [InlineData("remind Maiz, not Meez", "tell Meez I'm late", null)]
    [InlineData("call Torvenka not Dorvenka", "call Dorvenka", "call Torvenka")]
    [InlineData("no, call Torvenka, not Dorvenka", "call Dorvenka", "call Torvenka")]
    [InlineData("please call Torvenka, not Dorvenka", "call Dorvenka", null)]
    [InlineData("play Halvenda, not Halvinda", "play Halvinda on YouTube", "play Halvenda on YouTube")]
    [InlineData("play Halvenda on YouTube, not Halvinda", "play Halvinda on YouTube", "play Halvenda on YouTube")]
    [InlineData("send it to Quilby, not Quilbee", "send the photo to Quilbee", null)]
    [InlineData("to Quilby, not Quilbee", "send the photo to Quilbee", "send the photo to Quilby")]
    [InlineData("send the photo to Quilby, not to Quilbee", "send the photo to Quilbee", "send the photo to Quilby")]
    [InlineData("the Maiz folder, not the maze folder", "open the maze folder", null)]
    [InlineData("Maiz folder, not maze", "open the maze folder", "open the Maiz folder")]
    [InlineData("open Maiz not maze", "open the maze folder", null)]
    [InlineData("rename it Velmora, not Belmora", "rename the file to Belmora", null)]
    [InlineData("Dr. Velmora, not Belmora", "show the page of Dr. Belmora", null)]
    [InlineData("Dr. Velmora, not Dr. Belmora", "show the page of Dr. Belmora", null)]
    [InlineData("I said show Dr. Velmora, not Dr. Belmora", "show the page of Dr. Belmora", null)]
    [InlineData("workspace, not work space", "open the work space tab", "open the workspace tab")]
    [InlineData("work space, not workspace", "open the workspace tab", "open the work space tab")]
    [InlineData("open Table Center, not tablecenter", "open tablecenter", "open Table Center")]
    [InlineData("open Google Chrome, not Google", "open google", null)]
    [InlineData("Google Chrome, not Edge", "open Edge", null)]
    [InlineData("close the tab, not the window", "close the window", null)]
    [InlineData("minimize the window, not close it", "close the window", null)]
    [InlineData("minimize, not close", "close the window", "minimize the window")]
    [InlineData("down, not up", "turn the volume up", "turn the volume down")]
    [InlineData("mute the video, not pause", "pause the video", "mute the video")]
    [InlineData("Omar is coming on Monday, not Sunday", "what is on my list for Sunday", null)]
    [InlineData("Omar comes Monday, not Sunday", "what is on my list for Sunday", null)]
    [InlineData("remind me on Monday, not Sunday", "what is on my list for Sunday", null)]
    [InlineData("my flight leaves Monday, not Sunday", "what is on my list for Sunday", null)]
    [InlineData("Monday not Sunday", "what is on my list for Sunday", "what is on my list for Monday")]
    [InlineData("Omar won, not Khalid", "tell Khalid I'm late", null)]
    [InlineData("it was Omar, not Khalid", "tell Khalid I'm late", null)]
    [InlineData("tell Omar, not Khalid", "tell Khalid I'm late", "tell Omar I'm late")]
    [InlineData("Omar, not Khalid", "tell Khalid I'm late", "tell Omar I'm late")]
    [InlineData("ask Omar about it, not Khalid", "tell Khalid I'm late", null)]
    [InlineData("I drink tea, not coffee", "write a note about coffee", null)]
    [InlineData("buy tea, not coffee", "write a note about coffee", null)]
    [InlineData("I like blue, not red", "make a red logo", null)]
    [InlineData("blue, not red", "make a red logo", "make a blue logo")]
    [InlineData("make it blue, not red", "make a red logo", null)]
    [InlineData("blue and white, not red", "make a red logo", null)]
    [InlineData("a dog, not a cat", "draw a cat on a car", "draw a dog on a car")]
    [InlineData("dogs are better, not cats", "draw a cat on a car", null)]
    [InlineData("I am hot, not cold", "is it cold outside", null)]
    [InlineData("why not the calendar", "open the calendar", null)]
    [InlineData("not now", "open the calendar", null)]
    [InlineData("not the calendar, the invoice", "open the calendar", null)]
    [InlineData("why did you open Notepad, not Notion", "open Notepad", null)]
    [InlineData("not Motion, open Notion", "open Motion", "open Notion")]
    [InlineData("not Motion, open Notion please", "open Motion", null)]
    [InlineData("not Motion but Notion", "open Motion", "open Notion")]
    [InlineData("not Motion, find Notion", "open Motion", null)]
    [InlineData("I didn't say Motion, not at all", "open Motion", null)]
    [InlineData("Omar, not Khalid", "tell Khalid that Omar won", null)]
    [InlineData("Amr, not Omar", "tell Khalid that Omar won", "tell Khalid that Amr won")]
    [InlineData("Maiz, not Meez", "tell Meez and Omar hello", "tell Maiz and Omar hello")]
    [InlineData("tell Maiz and Omar, not Meez and Omar", "tell Meez and Omar hello", "tell Maiz and Omar hello")]
    [InlineData("Maiz and Omar, not Meez", "tell Meez and Omar hello", "tell Maiz and Omar hello")]
    [InlineData("Dana, not Zara", "send Sara the photo of Zara", "send Sara the photo of Dana")]
    [InlineData("send Dana, not Sara", "send Sara the photo of Zara", "send Dana the photo of Zara")]
    [InlineData("Marc, not Mark", "tell Mark that Mark won", null)]
    [InlineData("6 pm, not 7", "set an alarm for 7 pm", "set an alarm for 6 pm")]
    [InlineData("6, not 7 pm", "set an alarm for 7 pm", null)]
    [InlineData("6, not 7pm", "set an alarm for 7pm", null)]
    [InlineData("6pm, not 7pm", "set an alarm for 7pm", "set an alarm for 6pm")]
    [InlineData("6 pm, not 7 pm", "set an alarm for 7pm", "set an alarm for 6 pm")]
    [InlineData("6:15, not 6:50", "set an alarm for 6:50", "set an alarm for 6:15")]
    [InlineData("8:30, not 8", "set an alarm for 8", null)]
    [InlineData("8, not 8:30", "set an alarm for 8:30", null)]
    [InlineData("9, not 8", "set an alarm for 8:30", null)]
    [InlineData("15 not 50", "set the volume to 50", "set the volume to 15")]
    [InlineData("set it to 15, not 50", "set the volume to 50", null)]
    [InlineData("make it 15 percent, not 50", "set the volume to 50", null)]
    [InlineData("15, not 50", "set 50 rows and 15 columns", null)]
    [InlineData("15 rows, not 50", "set 50 rows and 20 columns", "set 15 rows and 20 columns")]
    [InlineData("at six, not five", "remind me at five to call Quilby", "remind me at six to call Quilby")]
    [InlineData("at six, not at five", "remind me at five to call Quilby", "remind me at six to call Quilby")]
    [InlineData("five thirty, not five", "remind me at five to call Quilby", null)]
    [InlineData("remind me at six, not five", "remind me at five to call Quilby", "remind me at six to call Quilby")]
    [InlineData("three rows, not 3 columns", "make 3 columns", "make three rows")]
    [InlineData("for three, not two", "book a table for two on Friday", "book a table for three on Friday")]
    [InlineData("Saturday at nine, not Friday", "book a table for two on Friday", null)]
    [InlineData("افتح كروم مو اكسل", "افتح اكسل", "افتح كروم")]
    [InlineData("كروم مو اكسل", "افتح اكسل", "افتح كروم")]
    [InlineData("مو اكسل، كروم", "افتح اكسل", "افتح كروم")]
    [InlineData("مو اكسل، افتح كروم", "افتح اكسل", "افتح كروم")]
    [InlineData("مش اكسل، قلت كروم", "افتح اكسل", "افتح كروم")]
    [InlineData("لا، قلت افتح كروم مو اكسل", "افتح اكسل", "افتح كروم")]
    [InlineData("قول لمايز مو لعمر", "قول لعمر اني متأخر", "قول لمايز اني متأخر")]
    [InlineData("لمايز مو لعمر", "قول لعمر اني متأخر", "قول لمايز اني متأخر")]
    [InlineData("مايز مو عمر", "قول لعمر اني متأخر", null)]
    [InlineData("اتصل بمايز مو عمر", "قول لعمر اني متأخر", null)]
    [InlineData("طيبة مو تيبة", "افتح ملف تيبة", "افتح ملف طيبة")]
    [InlineData("افتح ملف طيبة مو تيبة", "افتح ملف تيبة", "افتح ملف طيبة")]
    [InlineData("ابي طيبة مو تيبة", "افتح ملف تيبة", null)]
    [InlineData("الاثنين مو الاحد", "ذكرني يوم الاحد", "ذكرني يوم الاثنين")]
    [InlineData("يوم الاثنين مو الاحد", "ذكرني يوم الاحد", "ذكرني يوم الاثنين")]
    [InlineData("عمر بيجي يوم الاثنين مو الاحد", "شنو عندي يوم الاحد", null)]
    [InlineData("عمر بيجي الاثنين مو الاحد", "شنو عندي يوم الاحد", null)]
    [InlineData("6 مو 5", "ذكرني الساعة 5", "ذكرني الساعة 6")]
    [InlineData("الساعة 6 مو 5", "ذكرني الساعة 5", "ذكرني الساعة 6")]
    [InlineData("خلها 6 مو 5", "ذكرني الساعة 5", null)]
    [InlineData("سكر التبويب مو النافذة", "سكر النافذة", "سكر التبويب")]
    [InlineData("شغل اغنية قوية مو هادية", "شغل اغنية هادية", "شغل اغنية قوية")]
    [InlineData("7:50, not 6:50", "set an alarm for 6:50", "set an alarm for 7:50")]
    [InlineData("8:15, not 30", "set an alarm for 8:30", null)]
    [InlineData("قول لتورفنكا مو لتوربنكا", "قول لتوربنكا اني متأخر", "قول لتورفنكا اني متأخر")]
    [InlineData("تورفنكا مو توربنكا", "قول لتوربنكا اني متأخر", null)]
    [InlineData("كلم تورفنكا مو توربنكا", "كلم توربنكا", "كلم تورفنكا")]
    [InlineData("راسل تورفنكا مو توربنكا", "كلم توربنكا", null)]
    [InlineData("كلم لتورفنكا مو توربنكا", "كلم توربنكا", null)]
    [InlineData("موقع طيبة مو تيبة", "روح لموقع تيبة", null)]
    [InlineData("the one from Halvenda, not Halvinda", "read the email from Halvinda", null)]
    [InlineData("Halvenda not Halvinda please", "read the email from Halvinda", null)]
    [InlineData("from Halvenda, not from Halvinda", "read the email from Halvinda", "read the email from Halvenda")]
    [InlineData("Halvenda called, not Halvinda", "read the email from Halvinda", null)]
    [InlineData("Halvenda's, not Halvinda's", "read the email from Halvinda", null)]
    [InlineData("zoom out, not in", "zoom in on Quilbee", "zoom out on Quilbee")]
    [InlineData("italic, not bold", "make the text bold", "make the text italic")]
    [InlineData("underline it, not bold", "make the text bold", null)]
    [InlineData("pasta, not pizza", "order pizza for Meez", "order pasta for Meez")]
    [InlineData("cook pasta, not pizza", "order pizza for Meez", null)]
    [InlineData("is Quilby online, not Quilbee", "is Quilbee online", "is Quilby online")]
    [InlineData("Quilby is online, not Quilbee", "is Quilbee online", null)]
    [InlineData("Torvenka and Halvinda, not Dorvenka and Halvinda", "summarize the report from Dorvenka and Halvinda", "summarize the report from Torvenka and Halvinda")]
    [InlineData("Torvenka and Halvenda, not Dorvenka and Halvinda", "summarize the report from Dorvenka and Halvinda", "summarize the report from Torvenka and Halvenda")]
    [InlineData("I meant Torvenka, not Dorvenka", "summarize the report from Dorvenka and Halvinda", "summarize the report from Torvenka and Halvinda")]
    [InlineData("Halvinda, not Dorvenka", "summarize the report from Dorvenka and Halvinda", null)]
    [InlineData("3, not 2", "the price is 2.50", null)]
    [InlineData("2.15, not 2.50", "write 2.50 in the box", null)]
    [InlineData("send it to Maiz, not Omar", "send it to Omar", "send it to Maiz")]
    [InlineData("send it to Maiz not to Omar", "send it to Omar", "send it to Maiz")]
    [InlineData("tell Maiz, not Omar", "tell Omar I'm late", "tell Maiz I'm late")]
    [InlineData("the fee of Dr Samir, not Sami", "what's the fee of Dr Sami", "what's the fee of Dr Samir")]
    [InlineData("book it for Monday, not Sunday", "book the room for Sunday", null)]
    [InlineData("Monday, not Sunday", "what is on my calendar for Sunday", "what is on my calendar for Monday")]
    [InlineData("write it in Arabic, not English", "write the email in English", null)]
    [InlineData("in Arabic, not English", "write the email in English", "write the email in Arabic")]
    [InlineData("Omar is coming on Monday, not Sunday", "tell Maiz the meeting is on Sunday", null)]
    [InlineData("the clinic is closed on Friday, not Sunday", "tell Maiz the meeting is on Sunday", null)]
    [InlineData("I want it for the nurses, not the doctors", "make the table for the doctors", null)]
    [InlineData("show Quilbo, not Quilbee", "open the page of Quilbee", null)]
    [InlineData("not now, later", "what time is it now", null)]
    [InlineData("not the orders, the invoices", "make a sheet of the orders", null)]
    [InlineData("it's a doctor, not a patient", "write a reply to the patient", null)]
    [InlineData("tomorrow, not today", "what's the weather today", "what's the weather tomorrow")]
    [InlineData("June, not May", "find the report of May", "find the report of June")]
    [InlineData("to Arabic, not English", "translate this to English", "translate this to Arabic")]
    [InlineData("Arabic, not English", "translate this to English", "translate this to Arabic")]
    [InlineData("9, not 8", "write that the clinic opens at 8", "write that the clinic opens at 9")]
    [InlineData("not the last message, the first one", "read the last message", null)]
    [InlineData("that's nice, not bad", "write a post about the offer", null)]
    [InlineData("better, but not the offer I meant", "write a post about the offer", null)]
    [InlineData("it's about the new offer, not the old offer", "write a post about the offer", null)]
    [InlineData("Amr, not Omar", "find a beach near me", null)]                     // the wrong word was never said
    [InlineData("طيبة مو تيبة", "play Halvinda on YouTube", null)]
    [InlineData("blue, not red", "redo it", null)]
    [InlineData("Omar, not Khalid", "send khaled the address", "send Omar the address")]
    [InlineData("not Motion but Notion", "record this meeting", null)]
    [InlineData("Maiz, not Meez", "mashallah nice photo", null)]
    [InlineData("Maiz, not Meez", "open the maze folder", "open the Maiz folder")]  // but it was heard so
    [InlineData("Quilby comes back Monday, not Quilbee", "open Quilbee", null)]     // more words than the request had
    public void NotTheOneButTheOtherIsOneWordForAnother(string said, string before, string? right) => Assert.Equal(right, Correction.Of(said, before, [])?.Text);

    [Theory]
    [InlineData("open Quilby, not Quilbee", "open Quilbee", "Quilby")]
    [InlineData("open Quilby, not open Quilbee", "open Quilbee", "Quilby")]
    [InlineData("كلم تورفنكا مو توربنكا", "كلم توربنكا", "تورفنكا")]
    [InlineData("قول لمايز مو لعمر", "قول لعمر اني متأخر", null)]       // "to Maiz" is no name
    [InlineData("I said text Maiz I'm late", "tell Meez I'm late", null)]
    [InlineData("Halvenda's page, not Halvinda's page", "open Halvinda's page", null)]
    public void NothingIsLearntThatHoldsAVerbOrIsNoName(string said, string before, string? name)
    {
        var c = Correction.Of(said, before, [])!;
        Assert.Equal(name, c.Teaches(c.Wrong, w => w is "text" or "page") ? c.Right : null);
    }

    [Fact]
    public void AVerbNextToANameIsNeverLearntWithIt()
    {
        Assert.False(new Correction("", "infite Quilby", "invite Quilby").Teaches("infite Quilby", w => w == "invite"));
        Assert.False(new Correction("", "find Quilbo", "find Quilby").Teaches("find Quilbo", _ => false));
    }

    [Theory]
    [InlineData("no", "open Motion")]
    [InlineData("no, the other one", "open Motion")]
    [InlineData("no thanks", "open Motion")]
    [InlineData("I mean it", "open Motion")]
    [InlineData("no, that one", "open Motion")]
    [InlineData("not that, this", "open Motion")]
    [InlineData("I said stop", "open Motion")]
    [InlineData("open Chrome", "open Motion")]
    [InlineData("no, I said close everything on the desktop right now and go to sleep please", "open Motion")]
    [InlineData("I said 15", "set 50 rows and 20 columns")]
    [InlineData("I said banana", "open the calendar")]
    [InlineData("I mean the invoice from yesterday", "scroll down")]
    public void WhatIsNoClearCorrectionIsForTheAI(string said, string before) => Assert.Null(Correction.Of(said, before, ["Torvenko"]));

    [Theory]
    [InlineData("I said Sara", "tell Zara and Sarra that I'm late")]
    [InlineData("no, Torvenko", "ask Dorvenko or Torvenka about it")]
    [InlineData("no, I mean Khaled", "tell Khalid and Khalad hello")]
    [InlineData("not Omar, Amar", "tell Omar that Omar won")]
    [InlineData("Marc with a C", "tell Mark that Marq won")]
    public void TwoThatTheWordCouldBeForAreNeverChosenBetween(string said, string before) => Assert.Null(Correction.Of(said, before, []));

    [Fact]
    public void WithALetterIsNobodyWhenTwoNamesHaveIt()
    {
        Assert.Equal("open Marcusso", Correction.Of("Markusso with a C", "open Markusso", ["Marcusso", "Marlowe"])?.Text);
        Assert.Null(Correction.Of("Markusso with a C", "open Markusso", ["Marcusso", "Marcuso"]));
    }

    [Theory]
    [InlineData("open the maze folder", "open the Maiz folder", "maze", "Maiz")]
    [InlineData("open the maze folder", "open the maze folder", null, null)]
    [InlineData("open the maze folder", "what's the weather tomorrow", null, null)]
    [InlineData("open the maze folder", "close the maze folder", null, null)]
    public void WhatWasChangedByHandIsOneWord(string before, string after, string? wrong, string? right)
    {
        var c = Correction.Between(before, after);
        Assert.Equal((wrong, right), (c?.Wrong, c?.Right));
    }

    /// <summary>
    /// Every correction of a message that names two people, with names that sound alike: it puts in the name that was said and no other, in one place, and
    /// only where that place sounds clearly more like it than the other person does.
    /// </summary>
    [Fact]
    public void OfTwoPeopleOnlyTheOneThatWasClearlyMeantIsPutRight()
    {
        var names = "Omar Amr Amir Imran Khalid Khalifa Sarah Sahar Samir Salem Salman Mona Mina Maya Mazen Nour Nadia Huda Hadi Hala Hani Rania Rama Dina Dalal Faisal Fahed Firas Torvenka Quilby Umar Khalid Sarah Torvenka".Split(' ');
        int put = 0, left = 0;
        foreach (var says in new Func<string, string, string>[] { (a, b) => $"tell {a} that {b} is here", (a, b) => $"send {a} the photo of {b}", (a, b) => $"open the chat with {a} and call {b}" })
        foreach (var a in names)
            foreach (var b in names.Where(n => n != a))
                foreach (var x in names.Where(n => n != a && n != b))
                {
                    var before = says(a, b);
                    if (Correction.Of("no, I said " + x, before, []) is not { } c) { left++; continue; }
                    put++;
                    var other = c.Wrong == a ? b : a;
                    Assert.True(c.Right == x && c.Text == (c.Wrong == a ? says(x, b) : says(a, x)), $"{x} after “{before}”: {c}");
                    Assert.True(Sees.Likeness(x, c.Wrong) > Sees.Likeness(x, other) + 0.149, $"{x} could be for {a} or {b}: {c}");
                }
        Assert.True(put > 1000 && left > 1000, $"{put} put right, {left} left to the AI");
    }
}
