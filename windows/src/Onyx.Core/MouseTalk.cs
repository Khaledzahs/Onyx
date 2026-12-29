using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>Mouse commands and "make a new sheet" that run with no AI call. Whole phrases only, English and Arabic; everything longer goes on to <see cref="Router"/> and the AI.</summary>
public static class MouseTalk
{
    private static readonly Dictionary<string, Local> Phrases = Build();

    private static Dictionary<string, Local> Build()
    {
        var all = new Dictionary<string, Local>();
        void Add(Local what, params string[] said) { foreach (var s in said) all[Text.Fold(s)] = what; }
        // Router has the plain English "right click" and "double click".
        Add(new Local.ClickPointer(1, true), "right click", "right-click", "right click here", "right click this", "right click on this", "كليك يمين", "كلك يمين", "رايت كليك", "انقر بالزر الأيمن", "اضغط بالزر الأيمن", "اضغط الزر الأيمن");
        Add(new Local.ClickPointer(2, false), "double click", "double-click", "double click here", "double click this", "double click on this", "دبل كليك", "دبل كلك", "انقر مرتين", "اضغط مرتين", "انقر نقرتين");
        Add(Local.One(new Step.Click(0, With: new Tap(Count: 3))), "triple click", "triple-click", "triple click here", "triple click this", "انقر ثلاث مرات", "اضغط ثلاث مرات");
        Add(Local.One(new Step.Click(0, With: new Tap("middle"))), "middle click", "middle-click", "middle click here", "middle click this", "كليك وسط", "كلك وسط", "انقر بالزر الأوسط", "اضغط بالزر الأوسط", "اضغط الزر الأوسط");
        Add(Local.One(new Step.Hover(default)), "hover here", "hover over this", "hover on this", "hover over it", "حط الماوس هنا", "ضع الماوس هنا", "خل الماوس هنا");
        foreach (var (amount, lines) in new[] { ("", 12), (" a little", 4), (" a bit", 4), (" a lot", 40) })
        {
            Add(Local.One(new Step.Scroll(lines, true)), "scroll right" + amount, "scroll to the right" + amount);
            Add(Local.One(new Step.Scroll(-lines, true)), "scroll left" + amount, "scroll to the left" + amount);
        }
        Add(Local.One(new Step.Scroll(12, true)), "مرر يمين", "مرر لليمين", "مرر إلى اليمين", "سكرول يمين");
        Add(Local.One(new Step.Scroll(-12, true)), "مرر يسار", "مرر لليسار", "مرر إلى اليسار", "سكرول يسار");
        return all;
    }

    /// <summary>The page that makes one (<see cref="Sites"/>), the Office app that can when the owner names it, the programs that make one themselves, and what it is called.</summary>
    private static readonly (string Site, string App, string Exe, string Named, string Plain)[] Files =
    {
        ("new sheet", "Excel", "excel|soffice|scalc", "excel( (spread)?sheet| file| workbook)?|شيت اكسل|ملف اكسل|اكسل", "(google )?(spread)?sheets?|شيت|جدول|جدول بيانات"),
        ("new document", "Word", "winword|soffice|swriter", "word( doc(ument)?| file)?|مستند وورد|ملف وورد|وورد", "(google )?doc(ument)?s?|مستند|دوك"),
        ("new slides", "PowerPoint", "powerpnt|soffice|simpress", "power ?point( presentation| file)?|عرض بوربوينت|بوربوينت", "(google )?slides|slide ?(deck|show)|presentation|عرض|عرض تقديمي|سلايدات"),
        ("new email", "Outlook", "outlook|olk|hxoutlook|thunderbird", "outlook (e-?mail|mail|message)|ايميل اوتلوك", "(gmail )?(e-?mail|mail)( message)?|ايميل|بريد|بريد الكتروني"),
        ("new form", "", "$^", "$^", "(google )?forms?|نموذج|فورم"),
    };

    /// <param name="installed">Whether an app with this name is on the PC.</param>
    /// <param name="front">The program in front.</param>
    public static Local? Match(string raw, Func<string, bool> installed, string front = "")
    {
        var s = Text.Fold(Router.Clean(raw)).ToLowerInvariant();
        if (Phrases.TryGetValue(s, out var hit)) return hit;
        // "New sheet" alone can mean one more tab in the workbook, so a verb has to come first. "Open a document" needs "new".
        var asked = Regex.Match(s, "^(?:(?:make|create)(?: me)? (?:an? )?(?:(?:new|blank|empty) )?|open(?: me)?(?: up)? (?:an? )?(?:new|blank|empty) )(?<en>.+)$|^(?:اعمل|اعملي|سوي|سو|انشئ|انشي|افتح)(?: لي)? (?<ar>.+?) (?:جديد|جديده|فارغ|فارغه)$", RegexOptions.CultureInvariant);
        if (!asked.Success) return null;
        var thing = asked.Groups["en"].Value + asked.Groups["ar"].Value;
        foreach (var (site, app, exe, named, plain) in Files)
        {
            var office = Regex.IsMatch(thing, $"^({named})$", RegexOptions.CultureInvariant);
            if (office && installed(app)) return Local.One(new Step.Fresh(app));
            if (!office && !Regex.IsMatch(thing, $"^({plain})$", RegexOptions.CultureInvariant)) continue;
            // In Excel "a new sheet" may be one more tab, and in Outlook a new email is not for Gmail: the AI sees which.
            return Regex.IsMatch(front, $@"^({exe})\.", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? null : Local.One(new Step.Web(site, ""));
        }
        return null;
    }
}
