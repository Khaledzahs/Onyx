namespace Onyx.Core.Tests;

/// <summary>
/// Things told in passing and the later request where each one matters, all made up. They were written before the search was, and in turn:
/// the search was made better by looking at <see cref="Seen"/> only, so <see cref="Unseen"/> tells how it does with what nobody tried.
/// </summary>
internal static class RecallPairs
{
    private static readonly (string Told, string Asked)[] All =
    {
        ("my manager is Sara", "write to my manager that I'm running late"),
        ("I prefer short replies", "reply to Omar that we open at nine"),
        ("my daughter Lina has her birthday on the fourth of May", "when is Lina's birthday"),
        ("the wifi in the clinic is called BlueNet", "which wifi should I connect to"),
        ("I'm allergic to peanuts", "find me a recipe for dinner"),
        ("my car is a white Honda Civic", "search for new tyres for my car"),
        ("I parked on level three", "where did I park"),
        ("the printer on the second floor is broken", "which printer can I use"),
        ("my dentist is Doctor Haddad", "book me a dentist appointment"),
        ("I usually have lunch at one", "put a meeting with Adam around lunch"),
        ("Omar moved to the night shift", "is Omar working in the morning"),
        ("I use Firefox for work and Chrome at home", "open my work browser"),
        ("the report is due on Thursday", "when do I have to hand in the report"),
        ("my flight to Rome leaves on the twelfth at six", "what time is my flight"),
        ("call me Sam", "what is my name"),
        ("we are redesigning the website with a dark blue theme", "make a banner for the website"),
        ("my sister Huda lives in London", "what time is it where my sister lives"),
        ("I don't drink coffee, only tea", "order me something to drink"),
        ("the invoices are in the folder Accounts 2026", "open the invoices"),
        ("I hate long emails", "write an email to the supplier about the delay"),
        ("Khaled is the one who fixes the computers", "who can fix my computer"),
        ("our office closes at four during Ramadan", "when do we close in Ramadan"),
        ("my favourite team is Arsenal", "when does my team play next"),
        ("I'm learning Spanish", "find me a podcast to practise my Spanish"),
        ("the new price of the whitening is forty", "how much is the whitening now"),
        ("Dana is on holiday until Sunday", "ask Dana for the numbers"),
        ("I told the landlord the heating is broken", "write to the landlord again"),
        ("the project is called Falcon", "make a new folder for the project"),
        ("I sleep badly when I work late", "remind me to stop working tonight"),
        ("my wife's name is Mariam", "send my wife a message that I'm on my way"),
        ("I like my presentations with few words and big pictures", "make a presentation about dental care"),
        ("the meeting room on the left has no screen", "book a meeting room for tomorrow"),
        ("my glasses prescription is minus two", "order new glasses"),
        ("I weigh 82 kilos", "how many calories should I eat"),
        ("Yousef owes me twenty dinars", "who owes me money"),
        ("I finished the course on Excel", "which courses have I done"),
        ("the supplier is Medico and their contact is Rania", "email the supplier"),
        ("مديرتي اسمها نورة", "اكتب رسالة لمديرتي"),
        ("أحب الردود القصيرة", "رد على عمر"),
        ("سارة تشتغل في المختبر", "where does Sara work"),
        ("my bank is Gulf Bank", "open my bank's website"),
        ("I go to the gym on Mondays and Wednesdays", "am I free on Monday evening"),
        ("we stopped working with the old lab", "send the samples to the lab"),
        ("my mother is in hospital this week", "remind me to visit my mum"),
        ("the kids have school holidays from the tenth", "plan a trip with the children"),
        ("I want to buy a standing desk", "show me desks under two hundred"),
        ("Adam prefers to be called on his mobile", "call Adam"),
        ("our address is Palm Street 14", "fill in our address"),
        ("I always save my files on the D drive", "save this file"),
        ("the budget for the event is five thousand", "make a table of the event costs"),
        ("my team is Rana, Fadi and Joud", "write to my team that the meeting is off"),
        ("my laptop is a ThinkPad from 2023", "find a charger for my laptop"),
        ("I'm vegetarian", "find a restaurant for tonight"),
        ("I get a headache from bright screens", "switch to dark mode"),
        ("Nadia got married in June", "congratulate Nadia"),
        ("the doctor said I should walk more", "what did the doctor tell me"),
        ("we meet every Sunday at ten", "when is our weekly meeting"),
        ("I'm reading a book about Napoleon", "find a film about the book I'm reading"),
        ("the dog is called Biscuit", "what is our dog called"),
        ("my boss wants the numbers in dinars, not dollars", "make a sheet of the sales numbers for my boss"),
    };

    public static IEnumerable<(string Told, string Asked)> Everything => All;
    public static IEnumerable<(string Told, string Asked)> Seen => All.Where((_, n) => n % 2 == 0);
    public static IEnumerable<(string Told, string Asked)> Unseen => All.Where((_, n) => n % 2 == 1);

    /// <summary>Written when the search was done, and run once. Nothing was changed for them.</summary>
    public static readonly (string Told, string Asked)[] Fresh =
    {
        ("my landlord is Mr Petrov", "write to my landlord about the rent"),
        ("the back door code changed so use the front", "which door should I use"),
        ("my son started school in September", "when did my son start school"),
        ("I can't eat gluten", "find a bakery near me"),
        ("the scanner only works with the blue cable", "why does the scanner not work"),
        ("I'm saving up for a trip to Japan", "how much would a week in Japan cost"),
        ("our biggest customer is Northwind", "make a list of our customers"),
        ("Tom doesn't work here any more", "send Tom the schedule"),
        ("my knee hurts when I run", "make me a training plan for running"),
        ("I support the red team in the league", "who won the league"),
        ("the backup runs every night at two", "when does the backup run"),
        ("I prefer window seats", "book a seat on the train"),
        ("my nephew likes dinosaurs", "find a birthday present for my nephew"),
        ("the password reset takes a day", "how long does the reset take"),
        ("I keep my recipes in OneNote", "add this to my recipes"),
        ("we changed the logo last month", "put the logo on the poster"),
        ("my neighbour Paul has a spare key", "who has my spare key"),
        ("أنا ساكن في حولي", "وين أنا ساكن"),
        ("اجتماع الأقسام كل ثلاثاء", "متى اجتماع الأقسام"),
        ("I play chess with Marco on Fridays", "ask Marco if we play this week"),
    };

    /// <summary>Requests to which nothing that was told belongs. Each line that comes along with one is wrong.</summary>
    public static readonly string[] Plain =
    {
        "open Spotify", "scroll down", "close this tab", "what's the weather tomorrow", "play some jazz", "make the text bigger", "how far is the moon", "open Discord",
        "search for cheap shoes", "translate this page", "what does this say", "mute the sound", "open the settings", "take a screenshot", "tell me a joke",
        "what's fifteen percent of 240", "next song", "open YouTube and search for lofi", "copy this", "minimise the window", "set the volume to half",
        "who won the world cup in 2018", "read this page to me", "send it", "yes do it", "thanks", "good morning", "turn on bluetooth", "how do I make a pivot table", "rename this",
    };

    /// <summary>A few hundred everyday requests of other days, as they lie around in the same file.</summary>
    public static IEnumerable<string> Everyday(int count)
    {
        string[] apps = { "Discord", "Chrome", "Spotify", "Outlook", "Excel", "Notepad", "WhatsApp", "Word" }, people = { "Maiz", "Omar", "Sara", "Tom", "Huda", "Adam", "Dana", "Yousef" },
            things = { "a red jacket", "cheap flights to Paris", "garden chairs", "the opening hours of the museum", "a lamp", "a chess club", "used bikes", "winter boots" },
            texts = { "I'm late", "the meeting is at three", "lunch is ready", "I sent the file", "we can talk tomorrow", "the door is open", "it is raining", "thanks for the help" };
        string[] forms = { "open {0}", "tell {1} that {3}", "search for {2}", "close {0}", "write to {1} that {3}", "what is on this page", "play the next song on {0}", "how much is {2}", "reply to {1}", "scroll down", "make a note that {3}", "what did {1} write" };
        for (int n = 0; n < count; n++) yield return string.Format(forms[n % forms.Length], apps[n * 5 % 8], people[n * 3 / 2 % 8], things[n * 7 / 3 % 8], texts[n / 5 % 8]);
    }
}
