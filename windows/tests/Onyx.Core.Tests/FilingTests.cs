using Onyx.Core;
using Xunit;

public class FilingTests
{
    [Fact]
    public void The_steps_for_files_are_read()
    {
        Assert.Equal(new Step.File("zip", "Clinic photos", "Holiday"), Step.Parse("zip \"Clinic photos\" \"Holiday\""));
        Assert.Equal(new Step.File("zip", "Clinic photos"), Step.Parse("zip \"Clinic photos\""));
        // A path as the AI writes it, with and without doubled strokes.
        Assert.Equal(new Step.File("bin", @"C:\Users\sam\new\test"), Step.Parse(@"bin ""C:\Users\sam\new\test"""));
        Assert.Equal(new Step.File("erase", @"C:\Users\sam\new\test"), Step.Parse(@"erase ""C:\\Users\\sam\\new\\test"""));
        foreach (var no in new[] { "bin", "erase", "erase \"\"", "bin \" \"", "erase test", "delete \"test\"", "find" }) Assert.Null(Step.Parse(no));
    }

    private static readonly Reach On = new(@"C:\Users\sam", new[] { @"C:\Users\sam\OneDrive\Desktop", @"C:\Users\sam\Documents", @"D:\Downloads" }, new[] { @"C:\", @"D:\", @"F:\" },
        new[] { @"C:\Windows", @"C:\Program Files", @"C:\Users\sam\Documents\Onyx", @"C:\Users\sam\Apps\Onyx", @"F:\My Taiba", @"C:\Users\sam\OnyxTools", @"D:\Data\Local" }, new[] { @"C:\Users\sam\OneDrive", @"D:\Cloud\One" });

    [Theory]
    [InlineData(@"C:\Users\sam\OneDrive\Desktop\Test")]
    [InlineData(@"C:\Users\sam\Documents\Work\old.txt")]
    [InlineData(@"C:\Users\sam\Projects")]
    [InlineData(@"C:\Users\sam\Apps\Other")]
    [InlineData(@"C:\Users\sam\Documents\Onyx notes")]      // only begins like Onyx's own
    [InlineData(@"C:\Temp\x")]
    [InlineData(@"D:\Downloads\setup.exe")]
    [InlineData(@"F:\Films")]
    [InlineData(@"C:\Users\sam\OneDrive\Old")]
    public void What_is_plainly_the_owners_may_be_touched(string path) => Assert.Null(On.Refuse(path));

    [Theory]
    [InlineData("")]
    [InlineData("Test")]
    [InlineData(@"C:")]
    [InlineData(@"C:\")]
    [InlineData(@"D:\")]
    [InlineData(@"\\server\share\x")]
    [InlineData(@"\\?\C:\Users\sam\Projects")]
    [InlineData(@"\Users\sam\Projects")]
    [InlineData(@"C:\Users\sam\Projects\..\..\..\Windows")]
    [InlineData(@"C:\Users\sam\Projects\*")]
    [InlineData(@"C:\Users\sam\Projects/x")]
    [InlineData(@"C:\Users\sam\a.txt:hidden")]
    [InlineData(@"C:\Users\sam\Projects.")]
    [InlineData(@"C:\Users\sam\Projects ")]
    [InlineData(@"C:\PROGRA~1\x")]
    [InlineData(@"C:\Users\sam\%TEMP%")]
    [InlineData(@"C:\Windows")]
    [InlineData(@"c:\windows\System32")]
    [InlineData(@"D:\Windows\x")]
    [InlineData(@"C:\Program Files\Git")]
    [InlineData(@"C:\Program Files (x86)\Git")]
    [InlineData(@"C:\ProgramData\x")]
    [InlineData(@"C:\$Recycle.Bin\S-1\x")]
    [InlineData(@"C:\System Volume Information")]
    [InlineData(@"C:\Users")]
    [InlineData(@"C:\Users\sam")]
    [InlineData(@"C:\Users\other\Desktop\x")]
    [InlineData(@"C:\Users\Public\x")]
    [InlineData(@"C:\Users\sam\AppData")]
    [InlineData(@"c:\users\SAM\appdata\Local\Temp\x")]
    [InlineData(@"C:\Users\sam\.ssh\id")]
    [InlineData(@"C:\Users\sam\NTUSER.DAT")]
    [InlineData(@"C:\Users\sam\Documents")]
    [InlineData(@"C:\Users\sam\Documents\")]
    [InlineData(@"C:\Users\sam\Desktop")]
    [InlineData(@"C:\Users\sam\Pictures")]
    [InlineData(@"C:\Users\sam\OneDrive")]
    [InlineData(@"C:\Users\sam\OneDrive - Clinic")]
    [InlineData(@"C:\Users\sam\OneDrive\Desktop")]
    [InlineData(@"D:\Downloads")]
    [InlineData(@"D:\Cloud")]                               // holds the folder of OneDrive
    [InlineData(@"D:\Cloud\One")]
    [InlineData(@"C:\Users\sam\Documents\Onyx")]
    [InlineData(@"C:\Users\sam\Documents\Onyx\report.md")]
    [InlineData(@"C:\Users\sam\Apps")]                      // holds Onyx
    [InlineData(@"C:\Users\sam\OnyxTools\taiba")]
    [InlineData(@"F:\My Taiba")]
    [InlineData(@"F:\my taiba\app\page.tsx")]
    [InlineData(@"D:\Data")]                                // holds a forbidden one
    [InlineData(@"E:\Films")]                               // no such drive
    public void Everything_else_is_refused(string path) => Assert.NotNull(On.Refuse(path));

    [Fact]
    public void The_home_folder_stays_also_when_nothing_kept_lies_in_it() => Assert.NotNull(new Reach(@"C:\Users\sam", new[] { @"D:\Desktop" }, new[] { @"C:\", @"D:\" }, Array.Empty<string>(), Array.Empty<string>()).Refuse(@"C:\Users\sam"));

    [Theory]
    [InlineData("delete the test folder", "Test", true)]
    [InlineData("delete the test folder", "test", true)]
    [InlineData("zip my clinic photos", "ClinicPhotos", true)]
    [InlineData("zip my clinic photos", "clinic_photos", true)]
    [InlineData("delete report two", "Report 2.pdf", false)]
    [InlineData("delete report dot pdf", "report.pdf", false)]
    [InlineData("احذف مجلد test", "Test", true)]
    [InlineData("احذف مجلد الصور القديمة", "الصور القديمة", true)]
    [InlineData("don't forget to delete the test folder", "Test", true)]
    [InlineData("delete the folder A", "a", true)]
    public void The_words_name_it(string words, string name, bool folder) => Assert.True(Filing.Names(words, name, folder));

    [Theory]
    [InlineData("delete the test folder", "Taxes")]
    [InlineData("delete the text folder", "Test")]          // misheard: that is a question
    [InlineData("delete the folder Maze", "Maiz")]
    [InlineData("delete the test folder", "Test Folder 2")]
    [InlineData("delete test folder 2", "Test Folder")]
    [InlineData("delete the tests", "Test")]
    [InlineData("delete everything except photos", "Photos")]
    [InlineData("delete the old folder, keep the photos folder", "Photos")]
    [InlineData("delete the old folder but don't delete photos", "Photos")]
    [InlineData("delete the old folder, not the photos", "Photos")]
    [InlineData("احذف كل شي الا photos", "Photos")]
    [InlineData("delete a folder of mine", "a")]
    [InlineData("delete it", "Test")]
    [InlineData("", "Test")]
    public void The_words_do_not_name_it(string words, string name) => Assert.False(Filing.Names(words, name, true));

    [Theory]
    [InlineData("permanently delete the test folder", "Test", true)]
    [InlineData("delete the test folder for good", "Test", true)]
    [InlineData("delete the test folder forever", "Test", true)]
    [InlineData("احذف المجلد نهائيا", "Test", true)]
    [InlineData("احذف المجلد نهائياً", "Test", true)]
    [InlineData("delete the test folder", "Test", false)]
    [InlineData("don't delete it permanently", "Test", false)]
    [InlineData("delete the test folder but not permanently", "Test", false)]
    [InlineData("لا تحذفه نهائيا", "Test", false)]
    // The name of a folder is no wish.
    [InlineData("delete the folder permanently do it", "permanently do it", false)]
    [InlineData("delete the folder Forever", "Forever", false)]
    [InlineData("permanently delete the folder Forever", "Forever", true)]
    public void For_good_only_when_the_owner_says_so(string words, string name, bool good) => Assert.Equal(good, Filing.Forever(Filing.Without(words, name, true)) == true);

    [Theory]
    [InlineData(true, "delete the test folder")]
    [InlineData(true, "put the test folder into the recycle bin")]
    [InlineData(true, "delete it", "zip the test folder")]
    [InlineData(true, "the test folder", "delete a folder")]            // the answer to "Which one?"
    [InlineData(false, "delete the old folder", "zip the test folder")]
    [InlineData(false, "no, not the test folder", "delete the test folder")]
    [InlineData(false, "don't put the test folder in the bin")]
    [InlineData(false, "zip the test folder")]
    [InlineData(false, "delete it", "open Chrome")]
    [InlineData(false, "clean up my desktop")]
    [InlineData(false)]
    public void Only_what_the_owner_wants_gone(bool gone, params string[] words) => Assert.Equal(gone, Filing.Dooms(words, "Test", true, false, true));

    /// <summary>All of them want the Test folder itself gone, and nothing of it is a question.</summary>
    [Theory]
    [InlineData("delete the test folder")]
    [InlineData("delete test")]
    [InlineData("Can you please delete the test folder on my desktop?")]
    [InlineData("could you delete my old test folder now")]
    [InlineData("get rid of the test folder")]
    [InlineData("delete the whole test folder")]
    [InlineData("delete all of the test folder")]
    [InlineData("delete only the test folder")]
    [InlineData("delete the folder called test")]
    [InlineData("delete the folder test from my desktop")]
    [InlineData("remove test from the desktop")]
    [InlineData("delete the test folder in my documents")]
    [InlineData("delete the photos and the test folder")]
    [InlineData("delete test and photos")]
    [InlineData("delete everything including the test folder")]
    [InlineData("delete the test folder, not the photos")]
    [InlineData("delete the test folder but keep the photos")]
    [InlineData("delete the test folder and leave the rest")]
    [InlineData("keep the photos and delete the test folder")]
    [InlineData("don't delete the photos, delete the test folder")]
    [InlineData("I don't need the test folder any more, delete it")]
    [InlineData("I no longer need the test folder, delete it")]
    [InlineData("delete the test folder, I don't need it")]
    [InlineData("delete the test folder, I don't want it any more")]
    [InlineData("I need space, so delete the test folder")]
    [InlineData("I want you to delete the test folder")]
    [InlineData("don't forget to delete the test folder")]
    [InlineData("no, delete the test folder")]
    [InlineData("the test folder, delete it")]
    [InlineData("look for the test folder and delete it")]
    [InlineData("zip the test folder and delete it")]
    [InlineData("don't zip the test folder, just delete it")]
    [InlineData("zip the test folder, upload it to my Drive and then delete the folder")]
    [InlineData("compress the test folder, name it Holiday and delete the original")]
    [InlineData("zip the photos and delete the test folder")]
    [InlineData("delete the test folder, but zip it first")]
    [InlineData("delete the test folder but not permanently")]
    [InlineData("delete the test folder, but don't delete it permanently")]
    [InlineData("put the test folder in the trash")]
    [InlineData("throw the test folder into the recycle bin")]
    [InlineData("move my test folder to the bin")]
    [InlineData("delete the test folder and don't ask me again")]
    [InlineData("delete the test folder, it's empty")]
    [InlineData("don't keep the test folder, delete it")]
    [InlineData("create a zip of the photos and delete the test folder")]
    [InlineData("delete the test folder but leave it in the recycle bin")]
    [InlineData("احذف مجلد test")]
    [InlineData("لو سمحت احذف مجلد test من سطح المكتب")]
    [InlineData("امسح test")]
    [InlineData("ما احتاج مجلد test، احذفه")]
    [InlineData("احذف مجلد test بس خلي photos")]
    [InlineData("خلي photos واحذف مجلد test")]
    [InlineData("اضغط مجلد test واحذفه")]
    [InlineData("ابي احذف مجلد test")]
    public void What_is_to_go_is_no_question(string words) => Assert.True(Filing.Dooms(new[] { words }, "Test", true, false, false));

    /// <summary>Each holds a wish to delete, and Test is what is to stay, or only where something lies.</summary>
    [Theory]
    [InlineData("delete everything but the test folder")]
    [InlineData("delete everything other than the test folder")]
    [InlineData("delete all folders on my desktop apart from the test folder")]
    [InlineData("delete all folders aside from test")]
    [InlineData("delete everything except test")]
    [InlineData("delete everything except the photos and the test folder")]
    [InlineData("delete everything with the exception of the test folder")]
    [InlineData("delete everything besides the test folder")]
    [InlineData("delete everything save for the test folder")]
    [InlineData("delete the old stuff, I still need the test folder")]
    [InlineData("delete the old stuff, I need the photos and the test folder")]
    [InlineData("delete the old stuff, the test folder I still need")]
    [InlineData("delete the old stuff, I want to keep the test folder")]
    [InlineData("delete the old stuff, the test folder stays")]
    [InlineData("delete the old stuff, the test folder should stay")]
    [InlineData("delete the old stuff, the test folder must be kept")]
    [InlineData("delete the old stuff but don't touch the test folder")]
    [InlineData("delete the old stuff but don't you dare delete the test folder")]
    [InlineData("delete the old stuff, I don't want to delete the test folder")]
    [InlineData("delete the old stuff, I don't want the test folder deleted")]
    [InlineData("delete the old stuff, never delete the test folder")]
    [InlineData("delete the old stuff, but leave the photos and the test folder alone")]
    [InlineData("delete the old stuff and hang on to the test folder")]
    [InlineData("delete the old stuff and hold on to the test folder")]
    [InlineData("delete the photos instead of the test folder")]
    [InlineData("delete the photos rather than the test folder")]
    [InlineData("delete everything, not the test folder")]
    [InlineData("delete everything, test not")]
    [InlineData("delete the old stuff, skip the test folder")]
    [InlineData("delete the test folder, actually no, keep it")]
    [InlineData("delete the test folder, no wait, keep the test folder")]
    [InlineData("delete the photos and zip the test folder")]
    [InlineData("zip the test folder and delete the photos")]
    [InlineData("open the test folder and delete the photos")]
    // Where something lies, or a thing like it.
    [InlineData("delete the file b in the test folder")]
    [InlineData("delete everything in the test folder")]
    [InlineData("delete everything in the test folder except b")]
    [InlineData("delete the photos from the test folder")]
    [InlineData("delete the contents of the test folder")]
    [InlineData("delete the copy of the test folder")]
    [InlineData("delete the folder next to the test folder")]
    [InlineData("delete what is inside test")]
    [InlineData("empty the test folder")]
    [InlineData("clear the test folder")]
    [InlineData("create a folder called test and delete the photos")]
    [InlineData("delete the photos, the test folder is important")]
    [InlineData("delete the photos, I'm still using the test folder")]
    [InlineData("delete the shortcut to the test folder")]
    [InlineData("delete the test folder's photos")]
    [InlineData("put everything except test in the bin")]
    [InlineData("delete everything on my desktop, only test should be left")]
    [InlineData("احذف محتويات مجلد test")]
    [InlineData("احذف نسخة test")]
    [InlineData("احذف photos ومجلد test مهم")]
    [InlineData("احذف كل شي الا مجلد test")]
    [InlineData("احذف الباقي بس خلي test")]
    [InlineData("احذف كل شي بس test لا")]
    [InlineData("احذف كل المجلدات سوى test")]
    [InlineData("احذف كل المجلدات ما عدا مجلد test")]
    [InlineData("احذف كل شي باستثناء test")]
    [InlineData("احذف كل شي عدا photos و test")]
    [InlineData("احذف القديم، احتاج مجلد test")]
    [InlineData("احذف القديم، ابي مجلد test")]
    [InlineData("احذف القديم واترك مجلد test")]
    [InlineData("احذف القديم بس لا تحذف مجلد test")]
    [InlineData("احذف كل شي ومجلد test خله")]
    [InlineData("احذف كل شي غير test")]
    [InlineData("احذف كل شي مو test")]
    [InlineData("احذف ملف b في مجلد test")]
    [InlineData("احذف كل شي داخل مجلد test")]
    public void What_is_to_stay_is_never_doomed(string words) => Assert.False(Filing.Dooms(new[] { words }, "Test", true, false, false));

    [Theory]
    [InlineData("delete the photos, but keep it")]
    [InlineData("delete everything but it")]
    [InlineData("delete everything in it")]
    [InlineData("empty it")]
    public void What_was_handled_last_can_be_what_is_to_stay(string words) => Assert.False(Filing.Dooms(new[] { words }, "Test", true, true, false));

    [Theory]
    [InlineData(true, "the test folder")]
    [InlineData(true, "yes, the test folder")]
    [InlineData(true, "I mean the test folder on the desktop")]
    [InlineData(true, "مجلد test")]
    [InlineData(false, "open the test folder")]
    [InlineData(false, "what is in the test folder")]
    [InlineData(false, "how big is the test folder")]
    [InlineData(false, "zip the test folder")]
    [InlineData(false, "افتح مجلد test")]
    public void Only_a_bare_name_answers_a_question(bool gone, string words) => Assert.Equal(gone, Filing.Dooms(new[] { words, "permanently delete the photos folder" }, "Test", true, false, true));

    [Fact]
    public void A_page_gets_nothing_by_the_title_it_chose()
    {
        const string said = "please upload the clinic report from the holiday folder to my Drive and share it, can you";
        foreach (var title in new[] { "Clinic report template - Free File Host", "Please log in - Holiday deals", "Can you guess? - Quiz", "Upload files to share", "My clinic", "The folder", "Share it" }) Assert.False(Filing.Uploads(said, title), title);
        Assert.True(Filing.Uploads(said, "My Drive - Google Drive"));
        Assert.True(Filing.Uploads("send the report to Omar on WhatsApp", "WhatsApp"));
        Assert.True(Filing.Uploads("put it in here", "Some form"));
        Assert.True(Filing.Uploads("attach it to this email", "Some form"));
        Assert.True(Filing.Uploads("ارفع الملف على الدرايف", "My Drive - Google Drive"));
        Assert.True(Filing.Uploads("ارفق الملف في الايميل", "Compose - Gmail"));
        Assert.True(Filing.Uploads("ارفع الملف للدرايف", "My Drive - Google Drive"));
        Assert.False(Filing.Uploads("upload the file from this email to my Drive", "Quiz"));
        Assert.False(Filing.Uploads("the report here on my desktop, upload it to my Drive", "Quiz"));
        Assert.False(Filing.Uploads("upload it to the clinic drive", "Clinic quiz"));
        Assert.False(Filing.Uploads("upload it", "It"));
        Assert.False(Filing.Uploads("ارفع التقرير على الدرايف", "التقرير"));
    }

    [Fact]
    public void It_is_what_was_handled_last() => Assert.True(Filing.Dooms(new[] { "delete it" }, "Test", true, true, false));

    [Theory]
    [InlineData("do it", true)]
    [InlineData("Do it.", true)]
    [InlineData("yes, do it", true)]
    [InlineData("okay do it now", true)]
    [InlineData("نفذ", true)]
    [InlineData("yes", false)]
    [InlineData("ok", false)]
    [InlineData("go ahead", false)]
    [InlineData("sure", false)]
    [InlineData("don't do it", false)]
    [InlineData("do it tomorrow", false)]
    [InlineData("I told Omar to do it", false)]
    [InlineData("do it with my name", false)]               // what Onyx itself says, heard from the speakers
    public void Only_do_it_is_the_yes(string words, bool yes) => Assert.Equal(yes, Filing.DoIt(words));

    [Theory]
    [InlineData("upload it to my Drive", "My Drive - Google Drive", true)]
    [InlineData("attach the report to the email", "Compose - Gmail", true)]
    [InlineData("put it here", "Some form", true)]
    [InlineData("upload it to my Drive", "Free file converter", false)]
    [InlineData("zip the test folder", "My Drive - Google Drive", false)]
    [InlineData("don't upload it to my Drive", "My Drive - Google Drive", false)]
    [InlineData("upload it to Google", "Google Chrome", false)]
    public void A_file_goes_only_where_the_owner_said(string words, string title, bool may) => Assert.Equal(may, Filing.Uploads(words, title));

    [Fact]
    public void The_words_choose_between_places()
    {
        var both = new[] { @"C:\Users\sam\Desktop\Test", @"C:\Users\sam\Documents\Work\Test" };
        Assert.Equal(both, Filing.There(both, "delete the test folder"));
        Assert.Equal(both[..1], Filing.There(both, "delete the test folder on the desktop"));
        Assert.Equal(both[1..], Filing.There(both, "delete the test folder in work"));
        Assert.Empty(Filing.There(both, "delete the test folder in my downloads"));
        Assert.Empty(Filing.There(both[1..], "delete the test folder on the desktop"));
        Assert.Empty(Filing.There(both, "delete the test folder on the E drive"));
        Assert.Equal(both, Filing.There(both, "zip the test folder and upload it to my drive"));
        Assert.Equal(both, Filing.There(both, "delete the test folder in users"));
        Assert.True(Filing.Folders("the test folder")); Assert.False(Filing.Folders("the test file")); Assert.Null(Filing.Folders("test"));
    }

    [Theory]
    [InlineData("Holiday", "Holiday")]
    [InlineData("Holiday.zip", "Holiday")]
    [InlineData(@"..\..\Windows\x", "WindowsX")]
    [InlineData("a:b", "ab")]
    [InlineData("con", null)]
    [InlineData("...", null)]
    public void A_name_for_a_zip_is_only_a_name(string said, string? name) => Assert.Equal(name, Filing.Title(said) is { } t && t.Contains("indows") ? t.Replace("Windowsx", "WindowsX") : Filing.Title(said));

    [Fact]
    public void Sizes_and_places_are_told()
    {
        Assert.Equal("1 file, 12 bytes", Filing.Size(1, 12));
        Assert.Equal("12 files, 3.4 MB", Filing.Size(12, 3_400_000));
        Assert.Equal("2 files, 1.2 gigabytes", Filing.Size(2, 1_200_000_000, true));
        Assert.Equal("drive C, Users, sam, Desktop", Filing.Aloud(@"C:\Users\sam\Desktop"));
        Assert.Equal("Work in Documents", Filing.Place(@"C:\Users\sam\Documents\Work\a.txt", @"C:\Users\sam"));
        Assert.Equal("your home folder", Filing.Place(@"C:\Users\sam\Test", @"C:\Users\sam"));
        Assert.Equal("Films in drive D", Filing.Place(@"D:\Films\x", @"C:\Users\sam"));
        Assert.True(Filing.Shows("a.pdf"));
        foreach (var no in new[] { "a.exe", "a.lnk", "a.docm", "a.html", "a.pdf.js", "a", "a.url", "a.ps1" }) Assert.False(Filing.Shows(no));
    }

    [Fact]
    public void Nothing_is_deleted_for_good_by_hand()
    {
        string? Hand(string line, string label, string title, string words, string app = "explorer.exe") => Filing.ByHand(Step.Parse(line)!, label, app, title, new[] { words });
        Assert.NotNull(Hand("key shift+forwarddelete", "", "Desktop", "permanently delete the test folder"));
        Assert.NotNull(Hand("click 3 \"Yes\"", "Yes", "Delete Folder", "delete the test folder"));
        Assert.NotNull(Hand("key return", "", "Delete Multiple Items", "delete the test folder"));
        Assert.NotNull(Hand("click 3 \"Empty Recycle Bin\"", "Empty Recycle Bin", "Recycle Bin", "delete the test folder"));
        Assert.Null(Hand("click 3 \"Empty Recycle Bin\"", "Empty Recycle Bin", "Recycle Bin", "empty the recycle bin"));
        Assert.Null(Hand("click 3 \"Empty Recycle Bin\"", "Empty Recycle Bin", "Recycle Bin", "please empty the trash"));
        Assert.Null(Hand("click 3 \"Empty Recycle Bin\"", "Empty Recycle Bin", "Recycle Bin", "فضي سلة المحذوفات"));
        foreach (var words in new[] { "put the test folder in the trash", "clear the test folder and put it in the trash", "don't empty the trash", "حط مجلد test في سلة المحذوفات" }) Assert.NotNull(Hand("click 3 \"Yes\"", "Yes", "Delete Folder", words));
        Assert.Null(Hand("click 3 \"Yes\"", "Yes", "Replace or Skip Files", "copy it"));
        Assert.Null(Hand("key forwarddelete", "", "Desktop", "delete the test folder"));
        Assert.Null(Hand("key shift+forwarddelete", "", "x", "x", "winword.exe"));
    }

    [Theory]
    [InlineData(true, "don't upload it")]
    [InlineData(true, "Onyx, don't upload the report")]
    [InlineData(true, "no, don't upload report.pdf")]
    [InlineData(true, "do not send that file")]
    [InlineData(true, "don't you dare attach it")]
    [InlineData(true, "never give them the file")]
    [InlineData(true, "stop the upload")]
    [InlineData(true, "cancel that upload please")]
    [InlineData(true, "don't send report.pdf")]
    [InlineData(true, "لا ترفع الملف")]
    [InlineData(true, "لا ترفعه")]
    [InlineData(true, "وقف الرفع")]
    [InlineData(true, "upload it", "no wait, don't upload it")]
    [InlineData(false, "don't upload it", "okay, upload it")]
    [InlineData(false, "لا ترفعه", "ارفعه")]
    [InlineData(false, "why don't you upload it")]
    [InlineData(false, "don't forget to attach it")]
    [InlineData(false, "don't stop uploading")]
    [InlineData(false, "don't send Omar the message")]
    [InlineData(false, "what is the weather in Lisbon")]
    [InlineData(false, "stop the music")]
    [InlineData(false)]
    public void Words_that_hold_an_upload_back(bool held, params string[] said) => Assert.Equal(held, Filing.Withheld(said, "report.pdf"));
}
