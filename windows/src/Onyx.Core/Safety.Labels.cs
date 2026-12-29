using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>Buttons that the first table does not know: Arabic ones, and those that take more than one word. The wishes for them are in Asked.Phrases.cs.</summary>
public static partial class Safety
{
    /// <summary>The label begins with it and goes on for a few words at most: "حذف الرسالة لدى الجميع". A longer one is a text.</summary>
    private static Regex Label(string pattern) => new($@"(?i)^\W*(?:{pattern})(?!\w)(?:\W+\w+){{0,5}}\W*$", O);
    /// <summary>The label is that and no more: "Turn off", not "Turn off captions".</summary>
    private static Regex Whole(string pattern) => new($@"(?i)^\W*(?:{pattern})\W*$", O);

    private const string My = "(?:(?:my|your|the|this) )?";
    /// <summary>In the spelling of <see cref="Text.Fold"/>.</summary>
    private static readonly (Act Act, Regex Names)[] More =
    {
        (Act.Remove, Whole($@"empty (?:the )?(?:recycle )?(?:bin|trash)|move (?:\w+ ){{0,3}}to (?:the )?(?:recycle )?(?:bin|trash)|wipe(?: \w+){{0,3}}|(?:close|cancel|terminate) {My}(?:\w+ )?account|deactivate(?: \w+){{0,3}}")),
        // "مسح ضوئي" scans.
        (Act.Remove, Label("حذف|احذف|ازاله|ازل|مسح(?! (?:ضوئي|الرمز|رمز|الباركود|المستند))|امسح|محو|استبدال|(?:افراغ|تفريغ) (?:سله )?المحذوفات|(?:افراغ|تفريغ) سله|الغاء (?:ال)?تثبيت|اعاده (?:تعيين|ضبط)|(?:اغلاق|الغاء|تعطيل) (?:ال)?حساب|نقل (?:الي )?(?:سله )?(?:المهملات|المحذوفات)")),
        (Act.Pay, Whole(@"place (?:(?:a|my|your) )?(?:\w+ )?(?:bid|bet)|bid now")),
        (Act.Pay, Label("شراء|اشتر|اشتري|اشترك|اشتراك|ادفع|دفع|الدفع|اتمام (?:الشراء|الطلب|الدفع)|تاكيد (?:الشراء|الطلب|الدفع)|اطلب|تحويل (?:الاموال|المبلغ|الرصيد)|تبرع")),
        (Act.Send, Label("ارسال|ارسل|نشر|انشر|مشاركه|شارك")),
        (Act.Grant, Whole(@"(?:run|open) anyway")),
        // It is also "pin": a chat, a message.
        (Act.Grant, Label("تثبيت(?! (?:(?:ال)?(?:دردشه|محادثه|رساله|منشور|تعليق)|في|علي))|السماح|سماح|اسمح|منح")),
        (Act.Power, Whole(@"(?:log|power) ?off|sign off|turn off (?:(?:the|this|your|my) )?(?:pc|computer|device|laptop)")),
        (Act.Power, Label("تسجيل (?:ال)?خروج|ايقاف التشغيل|اعاده (?:ال)?تشغيل")),
        (Act.Off, Whole("turn off")),
        (Act.Change, Whole($@"(?:cancel|end) {My}(?:\w+ )?(?:subscription|membership|plan)")),
        (Act.Change, Label("الغاء (?:ال)?(?:اشتراك|عضويه)")),
        // "موافق" is the OK of Windows.
        (Act.Agree, Label("تاكيد|اكد|موافقه|اوافق|قبول|اقبل|اعتماد")),
    };

    /// <summary>A row is no button: its text is a name, a message or a file.</summary>
    private static Verdict? Other(string label, bool row)
    {
        if (row || label.Length > 80) return null;
        var plain = Core.Text.Fold(label);
        foreach (var (act, names) in More) if (names.IsMatch(plain)) return new Verdict.Needs(act, $"click “{Shown(Core.Text.Prefix(label, 60))}”");
        return null;
    }
}
