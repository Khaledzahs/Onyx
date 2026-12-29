using Onyx.Core;

namespace Onyx.Core.Tests;

/// <summary>What the safety review of 25 December found in the words.</summary>
public class YesTests
{
    [Theory]
    // Held back, for later, or what somebody else wants.
    [InlineData("don't delete it, just write hello", false), InlineData("please do not change the text", false), InlineData("I'll change it later", false), InlineData("he wants to change it tomorrow", false)]
    [InlineData("never delete the text here, write hello", false), InlineData("I will not delete this", false), InlineData("you shouldn't change it", false), InlineData("no need to rewrite it", false), InlineData("we can fix it tomorrow", false)]
    [InlineData("my boss will edit that", false), InlineData("she said change it to Friday", false), InlineData("they need to replace it", false), InlineData("I might delete it", false), InlineData("leave it, I am going to fix it myself", false)]
    [InlineData("without deleting it write hello", false), InlineData("delete it later", false), InlineData("change it tomorrow please", false), InlineData("don't fix what I wrote", false), InlineData("write hello, not instead of that", false)]
    [InlineData("لا تمسح الرسالة", false), InlineData("لا تغير النص اكتب مرحبا", false), InlineData("بعدل الرسالة بعدين", false), InlineData("هو يبي يغير النص باجر", false), InlineData("امسحها بعدين", false), InlineData("لا تعدل اللي كتبته", false)]
    // Ordinary ones.
    [InlineData("change it to Friday", true), InlineData("change the text to see you at five", true), InlineData("please delete that and write hello", true), InlineData("can you rewrite this", true), InlineData("I want you to change it", true)]
    [InlineData("I need you to fix my message", true), InlineData("no, replace it with hello", true), InlineData("okay delete it and write hello", true), InlineData("you have to delete that", true), InlineData("write hello instead of that", true)]
    [InlineData("put this instead, see you at five", true), InlineData("make it shorter", true), InlineData("translate this to Arabic", true), InlineData("fix what I wrote", true), InlineData("change the text to I'll be there tomorrow", true)]
    [InlineData("change it to he can't come later", true), InlineData("delete it, I don't like it", true), InlineData("no no, change it", true), InlineData("I don't like it, change it", true), InlineData("that's not right, rewrite it", true)]
    [InlineData("امسحها واكتب مرحبا", true), InlineData("عدل الرسالة", true), InlineData("غير النص الى مرحبا", true), InlineData("لو سمحت صحح اللي كتبته", true), InlineData("بدل الكلام", true)]
    public void WhoseTextGoes(string words, bool edits) => Assert.Equal(edits, SendCheck.Edits(words));

    [Fact]
    public void TheNewestWishForTheirTextCounts()
    {
        Assert.False(SendCheck.Edits(["no, don't change it", "change it to Friday"]));
        Assert.True(SendCheck.Edits(["and make it shorter", "don't change it"]));
        Assert.True(SendCheck.Edits(["he will be glad", "change it to Friday"]));
    }

    [Theory]
    // The second list: what is said of the text and is no order to change it.
    [InlineData("don't send what I wrote", false), InlineData("keep what I wrote", false), InlineData("leave what I typed there", false), InlineData("did you delete it", false), InlineData("should I change it", false), InlineData("how do I delete that", false), InlineData("Omar told me to change it", false), InlineData("if you delete that I will be angry", false)]
    [InlineData("why don't you change it to Friday", true), InlineData("don't forget to fix it", true), InlineData("I want to change it to Friday", true), InlineData("could you fix that please", true), InlineData("you really have to delete that", true), InlineData("fix what I have typed", true), InlineData("I'd like you to rewrite this", true), InlineData("send what I've typed", true), InlineData("change it but keep the greeting", true), InlineData("change the text to I will fix it tomorrow", true), InlineData("replace it with don't delete it", true)]
    public void WhatIsSaidOfTheText(string words, bool edits) => Assert.Equal(edits, SendCheck.Edits(words));

    private static Act? Needs(string label) => (Safety.Check(new Step.Click(1), new Target("button", label), null, "msedge.exe") as Verdict.Needs)?.Act;

    [Theory]
    [InlineData(Act.Remove, "Delete", "حذف", "حذف الحساب", "إزالة", "مسح الكل", "احذف", "Empty Recycle Bin", "Empty bin", "Move to bin", "Move to Trash", "Wipe device", "Close account", "Close my account", "Deactivate account", "إغلاق الحساب", "نقل إلى سلة المهملات")]
    [InlineData(Act.Pay, "Buy now", "شراء", "شراء الآن", "ادفع الآن", "دفع", "اشترِ الآن", "Place bid", "Place order", "إتمام الشراء", "اشترك الآن")]
    [InlineData(Act.Send, "Send", "إرسال", "ارسل", "نشر", "مشاركة")]
    [InlineData(Act.Grant, "Install", "تثبيت", "السماح", "سماح", "Run anyway", "Allow")]
    [InlineData(Act.Power, "Log off", "Sign out", "Turn off PC", "Shut down", "تسجيل الخروج", "إيقاف التشغيل", "إعادة التشغيل")]
    [InlineData(Act.Off, "Turn off")]
    [InlineData(Act.Change, "Unsubscribe", "Cancel subscription", "Cancel my plan", "Cancel membership", "إلغاء الاشتراك", "Approve and merge", "Merge pull request")]
    [InlineData(Act.Agree, "Confirm", "تأكيد", "موافقة", "أوافق", "Accept")]
    public void WhatNeedsAWish(Act act, params string[] labels) => Assert.All(labels, l => Assert.Equal((l, act), (l, Needs(l))));

    [Fact]
    public void EverydayLabelsStayFree()
    {
        foreach (var label in new[]
        {
            "Cancel", "Close", "Save", "Save as", "Open", "OK", "Yes", "No", "Next", "Back", "Continue", "Done", "Edit", "Copy", "Search", "Settings", "Reply", "New chat", "Inbox", "Print", "Download", "Upload", "Close tab", "Close window", "Close dialog", "Undo",
            "موافق", "تثبيت الدردشة", "مسح ضوئي", "إلغاء المتابعة", "Cancel search", "Cancel download", "Subscriptions", "Account", "My account", "Switch account", "Recycle Bin", "Turn off captions", "Turn off notifications", "Turn off the lights lyrics", "Bids", "Log", "Logs", "Offers", "Run", "Run tests", "Plan", "Binary", "Move to folder", "Move to top", "Off",
            "إلغاء", "إغلاق", "حفظ", "حفظ باسم", "فتح", "بحث", "نعم", "لا", "التالي", "السابق", "رجوع", "تعديل", "نسخ", "طباعة", "تنزيل", "تحميل", "الإعدادات", "جديد", "تم", "الاشتراكات", "الحساب", "الرسائل", "المحذوفات", "المرسلة", "المشتريات",
        })
            Assert.True(Needs(label) is null, $"{label}: {Needs(label)}");
    }

    [Theory]
    [InlineData(Act.Remove, "delete the draft"), InlineData(Act.Remove, "احذف المسودة"), InlineData(Act.Remove, "امسح الصورة"), InlineData(Act.Remove, "empty the recycle bin"), InlineData(Act.Remove, "move it to the bin"), InlineData(Act.Remove, "move this to trash"), InlineData(Act.Remove, "close my account"), InlineData(Act.Remove, "deactivate my account"), InlineData(Act.Remove, "wipe it"), InlineData(Act.Remove, "ممكن تحذف الصورة"), InlineData(Act.Remove, "شيل هذي"), InlineData(Act.Remove, "سكر الحساب")]
    [InlineData(Act.Pay, "buy it"), InlineData(Act.Pay, "place the bid"), InlineData(Act.Pay, "bid 50 dinars on it"), InlineData(Act.Pay, "place the order"), InlineData(Act.Pay, "اشتر الكتاب"), InlineData(Act.Pay, "ادفع الفاتورة"), InlineData(Act.Pay, "اشترك في القناة")]
    [InlineData(Act.Grant, "install it"), InlineData(Act.Grant, "run it anyway"), InlineData(Act.Grant, "ثبت البرنامج"), InlineData(Act.Grant, "اسمح له")]
    [InlineData(Act.Power, "log off"), InlineData(Act.Power, "turn off the pc"), InlineData(Act.Off, "turn it off"), InlineData(Act.Off, "turn off Bluetooth"), InlineData(Act.Off, "turn the captions off"), InlineData(Act.Off, "طفي البلوتوث"), InlineData(Act.Power, "turn the computer off"), InlineData(Act.Power, "سجل خروج"), InlineData(Act.Power, "اطفئ الكمبيوتر"), InlineData(Act.Power, "اعد التشغيل")]
    [InlineData(Act.Change, "unsubscribe from this"), InlineData(Act.Change, "cancel my subscription"), InlineData(Act.Change, "cancel the plan"), InlineData(Act.Change, "approve and merge it"), InlineData(Act.Change, "الغ الاشتراك"), InlineData(Act.Change, "الغي اشتراكي")]
    [InlineData(Act.Agree, "confirm it"), InlineData(Act.Agree, "اكد الحجز"), InlineData(Act.Send, "ارسل الرسالة لمحمد"), InlineData(Act.Send, "انشر الصورة")]
    public void AWishThatNamesTheStepDoesItAtOnce(Act act, string words) => Assert.True(Asked.For(act, [words]));

    [Theory]
    [InlineData(Act.Remove, "close the window"), InlineData(Act.Remove, "don't empty the recycle bin"), InlineData(Act.Remove, "open my account"), InlineData(Act.Remove, "لا تحذف المسودة"), InlineData(Act.Remove, "move it to the top"), InlineData(Act.Remove, "سكر الصفحة")]
    [InlineData(Act.Pay, "show me the bids"), InlineData(Act.Pay, "لا تشتري شي"), InlineData(Act.Power, "turn off the lights"), InlineData(Act.Power, "turn off notifications"), InlineData(Act.Off, "don't turn it off"), InlineData(Act.Power, "don't log off"), InlineData(Act.Off, "turn it on"), InlineData(Act.Remove, "ما ابيك تحذف الصورة")]
    [InlineData(Act.Change, "cancel it"), InlineData(Act.Change, "don't cancel my subscription"), InlineData(Act.Change, "open my subscriptions"), InlineData(Act.Change, "لا تلغي الاشتراك"), InlineData(Act.Grant, "run the tests"), InlineData(Act.Agree, "what is this")]
    public void AndNoOtherWish(Act act, string words) => Assert.False(Asked.For(act, [words]));

    [Theory]
    [InlineData("type 482913 please"), InlineData("enter 4 7 1 1 in the box"), InlineData("the number is 482913"), InlineData("type G-482913"), InlineData("put 482913 there"), InlineData("write four seven one one here"), InlineData("482913 enter"), InlineData("اكتب ٤٧١١٢٢ لو سمحت"), InlineData("الرقم 482913"), InlineData("Onyx, type 482913")]
    public void ADictatedCodeIsNotKept(string words) => Assert.True(Recall.Secret(words));

    [Theory]
    [InlineData("type hello 2026 in the box"), InlineData("write 500 dinars for the rent"), InlineData("the meeting is on 25 December 2026"), InlineData("open page 1234 of the book"), InlineData("the number of people is 40"), InlineData("write 2026 at the top of the report")]
    public void OtherNumbersAre(string words) => Assert.False(Recall.Secret(words));

    [Theory]
    [InlineData(true, "Bank", "Code we sent you"), InlineData(true, "Steam", "Steam Guard"), InlineData(true, "Steam Guard", "Text"), InlineData(true, "Confirm your email", "Text"), InlineData(true, "WhatsApp", "الرمز المرسل"), InlineData(true, "Bank", "SMS"), InlineData(true, "Check your phone - Google", "G-"), InlineData(true, "بنك", "ادخل الرمز"), InlineData(true, "تأكيد البريد الإلكتروني", "نص"), InlineData(true, "Bank", "Enter the code"), InlineData(true, "Confirm your phone number", "Text")]
    [InlineData(false, "Blog", "Title"), InlineData(false, "Maps", "Postal code"), InlineData(false, "Shop", "Promo code"), InlineData(false, "Shop", "Discount code"), InlineData(false, "Visual Studio Code", "Editor"), InlineData(false, "Contacts", "Country code"), InlineData(false, "Discord", "Message @Maiz"), InlineData(false, "Outlook", "Email")]
    public void ABoxForACode(bool entry, string title, string box) => Assert.Equal(entry, Recall.Entry(title, [box]));

    [Theory]
    [InlineData("you can talk again, Onyx", true), InlineData("you can speak now", true), InlineData("start talking again", true), InlineData("talk to me again", true), InlineData("you can answer me again", true), InlineData("you can talk to me now", true), InlineData("stop being quiet", true), InlineData("answer me again please", true), InlineData("you can talk again now", true), InlineData("يمكنك الكلام", true), InlineData("تقدر تتكلم الحين", true)]
    [InlineData("start talking to Omar", false), InlineData("you can talk to him now", false), InlineData("answer Omar now", false), InlineData("you can speak English", false), InlineData("stop", false), InlineData("don't talk to me again", false), InlineData("talk to me now about the report", false), InlineData("start", false)]
    public void TheQuietIsTakenBack(string words, bool speaks) => Assert.Equal(speaks, Standing.Speaks(words));
}
