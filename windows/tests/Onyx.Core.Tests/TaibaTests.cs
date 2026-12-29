using System.Diagnostics;
using Onyx.Checks;
using Xunit.Abstractions;

namespace Onyx.Core.Tests;

/// <summary>Questions about the hospital that need no AI, on made-up people and tests. The owner's own folder is only counted.</summary>
public sealed class TaibaTests(ITestOutputHelper output) : IDisposable
{
    /// <summary>A Thursday.</summary>
    private static readonly DateTime Now = new(2030, 1, 3, 10, 0, 0);
    private readonly string root = Directory.CreateTempSubdirectory("onyx-taiba-").FullName;
    private Taiba? made;
    private Taiba Data => made ??= new Taiba(TaibaSample.Write(root, Now.Date));
    public void Dispose() => Directory.Delete(root, true);
    private string? Say(string words, string? pick = null, params string[] told) => Data.Reply(words, Now, told, pick)?.Text;

    [Theory]
    [InlineData("What is Dr. Velda Quillam's consultation fee?")]
    [InlineData("how much is doctor Velda Quillam")]
    [InlineData("What's Velda Quillam's fee?")]
    [InlineData("please tell me what is the fee of dr velda norrin quillam")]
    [InlineData("How much does Dr Velda Quillam charge?")]
    // One vowel wrong in each.
    [InlineData("how much is doctor Vilda Quillem")]
    public void ADoctorsFee(string words) => Assert.Equal("Dr. Velda Norrin Quillam, Consultant, Cardiology: 41 KWD, as of 3 January.", Say(words));

    [Theory]
    [InlineData("Which department is Dr Tobren Haskett in?", "Dr. Tobren Al Haskett: Specialist, Cardiology, as of 3 January.")]
    [InlineData("which department is doctor Tobren Alhaskett in", "Dr. Tobren Al Haskett: Specialist, Cardiology, as of 3 January.")]
    [InlineData("what is dr velda quillam's specialty", "Dr. Velda Norrin Quillam: Consultant, Cardiology, as of 3 January.")]
    [InlineData("what grade is Dr. Orsina Feltrap?", "Dr. Orsina Feltrap: Registrar, Dental Surgery, as of 3 January.")]
    [InlineData("what is Dr Orsina Feltrap's fee", "Dr. Orsina Feltrap, Registrar, Dental Surgery: no fee is listed in the Taiba data of 3 January.")]
    [InlineData("Is Dr Velda Quillam in today?", "Dr. Velda Norrin Quillam, Cardiology, Thursday 3 January: clinic 09:00-13:00 and 16:00-20:00, as of 3 January.")]
    [InlineData("is doctor velda quillam in clinic tomorrow", "Dr. Velda Norrin Quillam, Cardiology, Friday 4 January: off, as of 3 January.")]
    [InlineData("when is Dr Velda Quillam in on Monday", "Dr. Velda Norrin Quillam, Cardiology, Monday 7 January: clinic 09:00-13:00 and 16:00-20:00, as of 3 January.")]
    [InlineData("does Dr Tobren Haskett have clinic on the 8th of January", "Dr. Tobren Al Haskett, Cardiology, Tuesday 8 January: on call, no clinic hours, on call 20:00-08:00, as of 3 January.")]
    [InlineData("what are dr orsina feltrap's hours today", "Dr. Orsina Feltrap, Dental Surgery, Thursday 3 January: on leave, as of 3 January.")]
    [InlineData("who has clinic in cardiology today", "Cardiology, Thursday 3 January: Dr. Velda Norrin Quillam 09:00-13:00 and 16:00-20:00, as of 3 January.")]
    [InlineData("who has clinic in cardiology tomorrow", "Cardiology, Friday 4 January: nobody has clinic hours, as of 3 January.")]
    public void TheOtherFactsOfADoctor(string words, string answer) => Assert.Equal(answer, Say(words));

    [Theory]
    [InlineData("How much is the quorium D test?", "Quorium D: 12.5 KWD, as of 3 January.")]
    [InlineData("how much is sunny quorium", "Quorium D: 12.5 KWD, as of 3 January.")]
    [InlineData("price of ZZT 0016", "Quorium D: 12.5 KWD, as of 3 January.")]
    [InlineData("what does zzt0017 cost", "Quorium D Total Panel: 30 KWD, as of 3 January.")]
    [InlineData("how much is a left elbow mri", "MRI Elbow Left: 90 KWD, as of 3 January.")]
    [InlineData("how much is the whole leg MRI at Taiba", "MRI Whole Leg: the price is not confirmed, as of 3 January.")]
    // What the data marks is told with the mark.
    [InlineData("how much is the brindle factor test", "Brindle Factor: 8 KWD, usually requested together with Brindle Two, as of 3 January.")]
    [InlineData("how much is the zellin count", "Zellin Count: 6 KWD (Only with a referral), as of 3 January.")]
    [InlineData("how much is the wexley peel", "Wexley Peel: From 65 KWD, not active yet, as of 3 January.")]
    [InlineData("how much is the wexley laser", "Wexley Laser: no confirmed price (Ask department), as of 3 January.")]
    public void APrice(string words, string answer) => Assert.Equal(answer, Say(words));

    [Theory]
    [InlineData("كم كشفية الدكتورة فيلدا كويلام؟", "د. فيلدا نورين كويلام، القلب: 41 د.ك، حسب بيانات 3 January")]
    [InlineData("كم سعر تحليل كوريوم د؟", "كوريوم د: 12.5 د.ك، حسب بيانات 3 January")]
    public void InArabic(string words, string answer) => Assert.Equal(answer, Say(words));

    [Fact]
    public void AnUnpricedServiceGetsNoNumber() => Assert.DoesNotMatch(@"\d+ KWD|0\.", Say("how much is the whole leg MRI")!);

    [Theory]
    [InlineData("is Dr Velda Quillam in on 28 January", "28 January")]
    [InlineData("is Dr Velda Quillam in on December 30", "30 December")]
    [InlineData("who has clinic in cardiology on 12 January", "12 January")]
    public void ADayOutsideTheRosterHasNoHours(string words, string day)
    {
        var said = Say(words);
        Assert.StartsWith("My roster covers 3 January to 9 January only, so I do not know ", said);
        Assert.EndsWith(day + ".", said);
        Assert.DoesNotContain(":", said);
    }

    [Theory]
    [InlineData("what is doctor Velda's fee", "Do you mean Dr. Velda Norrin Quillam, Cardiology?")]
    [InlineData("how much is Dr Tobren", "Which one: Dr. Tobren Al Haskett, Cardiology; or Dr. Tobren Mizzle, Dental Surgery?")]
    // Not their own first name, or another name that only sounds like it.
    [InlineData("what is Dr Norrin Quillam's fee", "Do you mean Dr. Velda Norrin Quillam, Cardiology?")]
    [InlineData("what is Dr Orsana Veltrap's fee", "Do you mean Dr. Orsina Feltrap, Dental Surgery?")]
    [InlineData("how much is an elbow MRI", "Which one: MRI Elbow Left; or MRI Elbow Right?")]
    public void AFirstNameOrTwoThatFitIsAskedBack(string words, string question)
    {
        Assert.Equal(new Taiba.Answer(question, true), Data.Reply(words, Now));
        Assert.Equal(new Taiba.Answer(question, true), Data.Reply(words, Now, new[] { "nothing about it" }));
    }

    [Theory]
    [InlineData("what is doctor Velda's fee", "yes", "Dr. Velda Norrin Quillam, Consultant, Cardiology: 41 KWD, as of 3 January.")]
    [InlineData("how much is Dr Tobren", "the one in cardiology", "Dr. Tobren Al Haskett, Specialist, Cardiology: 23 KWD, as of 3 January.")]
    [InlineData("how much is Dr Tobren", "Mizzle", "Dr. Tobren Mizzle, Specialist, Dental Surgery: 19 KWD, as of 3 January.")]
    [InlineData("how much is Dr Tobren", "the second one", "Dr. Tobren Mizzle, Specialist, Dental Surgery: 19 KWD, as of 3 January.")]
    [InlineData("how much is an elbow MRI", "the right one", "MRI Elbow Right: 95 KWD, as of 3 January.")]
    [InlineData("what is doctor Velda's fee", "no", null)]
    [InlineData("how much is Dr Tobren", "yes", null)]
    [InlineData("how much is Dr Tobren", "open Spotify", null)]
    [InlineData("how much is Dr Tobren", "the third", null)]
    public void TheChoiceAfterIt(string words, string pick, string? answer) => Assert.Equal(answer, Say(words, pick));

    [Theory]
    // On the screen, or not a whole question about one thing.
    [InlineData("how much is it")]
    [InlineData("how much is this")]
    [InlineData("how much is the elbow")]
    [InlineData("how much is quorium D and open Spotify")]
    [InlineData("what is the price")]
    [InlineData("open Spotify")]
    [InlineData("tell Dr Velda Quillam that I am late")]
    [InlineData("does quorium d need fasting")]
    // Nobody of that name, or the sentence says more than a name.
    [InlineData("what is Dr Velda Mizzle's fee")]
    [InlineData("what is Dr Garrick Stolvane's fee")]
    [InlineData("is Dr Velda Quillam in next Monday")]
    [InlineData("when is Dr Velda Quillam in")]
    [InlineData("is Dr Velda Quillam in Paris")]
    [InlineData("who is available in Spotify")]
    // The owner knows better, or there is more to say.
    [InlineData("what is Dr Wendrick Plomley's fee")]
    [InlineData("is Dr Wendrick Plomley in today")]
    [InlineData("who has clinic in dental surgery today")]
    [InlineData("how much is marrowic acid")]
    // Emergency duty is no clinic, and the list has only clinics.
    [InlineData("who is on duty in cardiology today")]
    [InlineData("which doctors are available in cardiology")]
    public void TheRestIsForTheAi(string words) => Assert.Null(Data.Reply(words, Now));

    [Theory]
    [InlineData("what is Dr Velda Quillam's fee", "Velda Quillam takes 50 now")]
    [InlineData("what is Dr Velda Quillam's fee", "doctor Velda takes 50 now")]
    [InlineData("how much is quorium D", "quorium D is 15 from today")]
    [InlineData("how much is quorium D", "ZZT0016 went up")]
    public void WhatTheOwnerSaidSinceIsNotOverruled(string words, string told)
    {
        Assert.NotNull(Say(words, null, "the party is at eight"));
        Assert.Null(Say(words, null, told));
    }

    [Fact]
    public void AnOldPriceSaysItsYear() => Assert.Equal("Quorium D: 12.5 KWD, as of 3 January 2030.", Data.Reply("how much is quorium D", Now.AddYears(1))?.Text);

    [Theory]
    [InlineData("services")]
    [InlineData("doctors")]
    [InlineData("meta")]
    public void AHalfWrittenFileIsNoData(string file)
    {
        _ = Data;
        var path = Path.Combine(root, "reply-assistant", "skill", "data", file + ".json");
        File.WriteAllText(path, File.ReadAllText(path)[..^20]);
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => new Taiba(root));
    }

    [Fact]
    public void WithoutTheOwnersOwnLinesThereIsNoData()
    {
        _ = Data;
        File.WriteAllText(Path.Combine(root, "reply-assistant", "skill", "SKILL.md"), "# Other\n");
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => new Taiba(root));
        Assert.Null(Taiba.Changed(Path.Combine(root, "nowhere")));
    }

    // ---- what the site lists ----

    private Taiba? listed;
    private Taiba Site => listed ??= new Taiba(TaibaSample.Write(root, Now.Date), site: TaibaSample.Site(Path.Combine(root, "site"), root, Now.Date));
    private Taiba.Answer? Ask(string words, params string[] told) => Site.Reply(words, Now, told);

    [Theory]
    [InlineData("extension for cardiology")]
    [InlineData("what's the extension of the cardiology department?")]
    [InlineData("give me the heart institute's extension")]
    [InlineData("tell me cardiology extension number please")]
    [InlineData("which extension is cardiology")]
    [InlineData("what's the number for the heart department")]
    [InlineData("do you have an extension for cardio")]
    [InlineData("كم رقم القلب")]
    [InlineData("كم تحويلة القلب؟")]
    [InlineData("رقم تحويلة قسم القلب")]
    public void TheExtensionOfADepartment(string words)
    {
        var said = Ask(words)!;
        Assert.Contains("300", said.Aloud ?? said.Text);
        foreach (var part in new[] { "301", "302", "3 January" }) Assert.Contains(part, said.Text);
        Assert.DoesNotContain("410", said.Text);
    }

    [Theory]
    [InlineData("what is Dr Velda Quillam's extension", "Dr. Velda Norrin Quillam, Cardiology: extension 301, as of 3 January.")]
    [InlineData("extension for doctor Tobren Haskett", "Dr. Tobren Al Haskett, Cardiology: extension 300 of the clinic, as of 3 January.")]
    [InlineData("extension of Dr Orsina Feltrap", "Dr. Orsina Feltrap, Dental Surgery: no extension is listed, as of 3 January.")]
    [InlineData("what is the extension of Marbeth Sool", "Marbeth Sool, Coordinator, Cardiology: extension 302, as of 3 January.")]
    [InlineData("which floor is Dr Velda Quillam on", "Dr. Velda Norrin Quillam, Cardiology: floor 1, as of 3 January.")]
    [InlineData("which floor is Dr Tobren Mizzle on", "Dr. Tobren Mizzle, Dental Surgery: ground floor, as of 3 January.")]
    [InlineData("where is the cardiology department", "Cardiology: floor 1, as of 3 January.")]
    [InlineData("which floor is bone care on", "Bone Care: B floor, as of 3 January.")]
    [InlineData("في اي دور دكتورة فيلدا كويلام", "د. فيلدا نورين كويلام: الدور 1، حسب بيانات 3 January")]
    public void TheExtensionAndTheFloorOfAPerson(string words, string answer) => Assert.Equal(answer, Ask(words)?.Text);

    [Theory]
    [InlineData("do you have any extensions")]
    [InlineData("what extensions do you have?")]
    [InlineData("give me all the extensions")]
    [InlineData("عندك تحويلات؟")]
    public void AllExtensions(string words)
    {
        var said = Ask(words)!;
        foreach (var part in new[] { "300", "410 / 411", "605", "606", words[0] > 'z' ? "العظام" : "Bone Care" }) Assert.Contains(part, said.Text);
        Assert.Contains("5", said.Aloud);
        Assert.True(said.Aloud!.Length < 200, said.Aloud);
    }

    [Fact]
    public void ADepartmentWithoutANumberSaysSoAndGivesItsPeople()
    {
        var said = Ask("extension for bone care")!.Text;
        Assert.Contains("no extension of its own is listed", said);
        Assert.Contains("Garlen Toft: 520", said);
    }

    [Theory]
    [InlineData("give me all the doctors in dental surgery, the full list")]
    [InlineData("list the dental surgery doctors")]
    [InlineData("what are the names of the doctors in the dental department")]
    [InlineData("give me the fees for all dental doctors")]
    [InlineData("all doctors in dental surgery and their fees")]
    [InlineData("who are the dentists")]
    [InlineData("give me everybody in dental surgery")]
    [InlineData("which doctors do you have in dental surgery")]
    [InlineData("how many doctors are there in the dental surgery department?")]
    [InlineData("who works in dental surgery")]
    [InlineData("كل دكاترة الاسنان")]
    public void EveryDoctorOfADepartment(string words)
    {
        var said = Ask(words)!;
        var arabic = words[0] > 'z';
        foreach (var name in arabic ? new[] { "ميزل", "فلتراب", "بلوملي" } : new[] { "Tobren Mizzle", "Orsina Feltrap", "Wendrick Plomley" }) Assert.Contains(name, said.Text);
        Assert.Contains("3", said.Aloud);
        Assert.DoesNotContain("Quillam", said.Text);
        // Their fee is another one for the owner, so the list shows that beside it.
        Assert.Contains("fee is 44 KWD", said.Text);
    }

    [Fact]
    public void AllDoctorsOfTheHospital() => Assert.All(Site.Doctors, d => Assert.Contains(d.NameEn, Ask("give me the list of all doctors")!.Text));

    [Fact]
    public void AListShowsWhatWasSaidSince() => Assert.Contains("Velda Quillam has left us", Ask("all cardiology doctors", "Velda Quillam has left us", "buy milk") is { } a && !a.Text.Contains("milk", StringComparison.Ordinal) ? a.Text : "");

    [Theory]
    [InlineData("what vitamins tests do you have", "Quorium D: 12.5 KWD (ZZT0016)|Quorium D Total Panel: 30 KWD (ZZT0017)")]
    [InlineData("what are the prices of the MRI scans", "MRI Elbow Left: 90 KWD|MRI Whole Leg")]
    [InlineData("what lab tests do you have", "Lab: 5 in the list|Quorium D|Brindle Factor|Marrowic Acid")]
    [InlineData("what imaging do you have", "Imaging: 3 in the list")]
    [InlineData("list all the MRI scans", "MRI Elbow Left: 90 KWD|MRI Elbow Right: 95 KWD|MRI Whole Leg: the price is not confirmed")]
    [InlineData("what are the delivery packages", "Normal Delivery, 2 nights: Plain Room 511, Cloud Suite 722 KWD|Cesarean Delivery, 3 nights: Plain Room 633, Cloud Suite 844 KWD|83")]
    [InlineData("how much is a normal delivery in the cloud suite", "Normal Delivery, 2 nights: Cloud Suite 722 KWD")]
    [InlineData("كم سعر الولادة القيصرية", "ولادة قيصرية|633|844")]
    public void WholeListsOfServices(string words, string parts) => Assert.All(parts.Split('|'), p => Assert.Contains(p, Ask(words)!.Text));

    [Theory]
    [InlineData("extension for the zembla department")]
    [InlineData("what is the extension of Garrick Stolvane")]
    [InlineData("all the doctors in zembla")]
    [InlineData("all the doctors in cardiology who speak French")]
    [InlineData("which doctors are in cardiology today")]
    [InlineData("send all the doctors in cardiology a message")]
    [InlineData("add an extension to my browser")]
    [InlineData("what is a file extension")]
    [InlineData("extension cord")]
    [InlineData("where is my phone")]
    [InlineData("where is the department")]
    [InlineData("what is the number of the plumber")]
    [InlineData("what number is this")]
    [InlineData("how much is the delivery")]
    [InlineData("how much is delivery from Amazon")]
    [InlineData("كل الاطباء في زمبلا")]
    public void WhatTheSiteDoesNotListIsForTheAi(string words) => Assert.Null(Ask(words));

    [Fact]
    public void TheNewerOfTheTwoWins()
    {
        Assert.StartsWith("Dr. Tobren Al Haskett, Specialist, Cardiology: 24 KWD", Ask("what is Dr Tobren Haskett's fee")!.Text);
        // The owner has renewed their own files since: their fee, and the floor that only the site has.
        var owner = TaibaSample.Write(Path.Combine(root, "later"), Now.Date);
        var later = new Taiba(owner, site: TaibaSample.Site(Path.Combine(root, "earlier"), owner, Now.Date.AddDays(-2)));
        Assert.Equal("Dr. Tobren Al Haskett, Specialist, Cardiology: 23 KWD, as of 3 January.", later.Reply("what is Dr Tobren Haskett's fee", Now)?.Text);
        Assert.Equal("Dr. Velda Norrin Quillam, Cardiology: floor 1, as of 1 January.", later.Reply("which floor is Dr Velda Quillam on", Now)?.Text);
    }

    [Theory]
    [InlineData("site")]
    [InlineData("doctors")]
    [InlineData("meta")]
    public void ADamagedSnapshotIsNeverHalfRead(string file)
    {
        var from = TaibaSample.Write(root, Now.Date);
        var site = TaibaSample.Site(Path.Combine(root, "site"), from, Now.Date);
        var path = Path.Combine(site, file + ".json");
        File.WriteAllText(path, File.ReadAllText(path)[..40]);
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => new Taiba(from, site: site));
        File.Delete(Path.Combine(site, "meta.json"));
        Assert.Empty(new Taiba(from, site: site).Extensions);
    }

    [Theory]
    [InlineData("Always say KD instead of KWD", "12.5 KD")]
    [InlineData("instead of KWD, say KD", "12.5 KD")]
    [InlineData("say \"dinar\", not \"KWD\"", "12.5 dinar")]
    [InlineData("answer in English", "12.5 KWD")]
    [InlineData("never say sorry", "12.5 KWD")]
    public void ARuleAboutAWordHolds(string rule, string part) => Assert.Contains(part, Ask("how much is quorium D")!.Worded(new[] { rule }).Text);

    [Fact]
    public void HowOldItIs() => Assert.StartsWith("The Taiba data is of 3 January 2030", Ask("how old is your Taiba data")!.Text);

    [Theory]
    [InlineData("which number do I dial for somebody in cardiology", "Marbeth Sool, Coordinator, Cardiology: 302")]
    [InlineData("I need the extension of the zembla people", "Extensions are listed for these departments only: Bone Care; Cardiology 300; ")]
    [InlineData("what does code plaid mean", "Code Plaid: Code Plaid means that the lift is stuck.")]
    [InlineData("what do I do when the doctor is not known", "Book by the priority list.")]
    [InlineData("how much does a delivery cost", "Normal Delivery, 2 nights: Plain Room 511 KWD, Cloud Suite 722 KWD")]
    [InlineData("give me the long wait script", "We are sorry for the long wait.")]
    [InlineData("tell me about Dr Velda Quillam", "floor 1; extension 301; booking: Walk-in")]
    [InlineData("give me the reply script for Dr Velda Quillam", "Script number 0")]
    [InlineData("which address gets the printer email", "secret.address")]
    public void TheAiGetsWhatTheSiteLists(string words, string part) => Assert.True(Site.Block(words, Now) is var block && block.Contains(part, StringComparison.Ordinal), block);

    [Theory]
    [InlineData("where is my phone")]
    [InlineData("what is the number of the plumber")]
    [InlineData("what is in the back of this page")]
    public void TheAiGetsNothingOfItForAnythingElse(string words) => Assert.Equal("", Site.Block(words, Now));

    [Fact]
    public void AKeyOnTheSiteStaysOut()
    {
        var from = TaibaSample.Write(root, Now.Date);
        var site = TaibaSample.Site(Path.Combine(root, "site"), from, Now.Date);
        var path = Path.Combine(site, "site.json");
        File.WriteAllText(path, File.ReadAllText(path).Replace("Say it twice.", "password: hunter2222", StringComparison.Ordinal));
        Assert.DoesNotContain("hunter2222", new Taiba(from, site: site).Block("what does code plaid mean", Now, Array.Empty<(DateTime, string, bool)>()));
    }

    // ---- what the AI gets ----

    private string Turn(string words, params (DateTime, string)[] told) => new Taiba(TaibaSample.Write(root, Now.Date), TaibaSample.Papers, "2030-01-02").Block(words, Now, told.Select(t => (t.Item1, t.Item2.TrimStart('~'), t.Item2.StartsWith('~'))));

    [Theory]
    [InlineData("does quorium D need fasting?", "Fast for 10 hours")]
    [InlineData("what does the brindle factor test cost", "Brindle Two")]
    [InlineData("does the MRI of the whole leg need fasting", "(price not confirmed: tell no price)")]
    [InlineData("does doctor Velda Quillam see children", "Doctor: Dr. Velda Norrin Quillam, د. فيلدا نورين كويلام, Consultant, Cardiology, fee 41 KWD, sees Adults; Thu 3 Jan clinic 09:00-13:00 and 16:00-20:00; Fri 4 Jan off; ")]
    [InlineData("is there a consultant in cardiology", "Doctor: Dr. Tobren Al Haskett")]
    [InlineData("which doctor for a sore knee", "[atlas.json] {\"group\":\"Bones\"")]
    [InlineData("which doctor for a sore knee", "Doctor: Dr. Orsina Feltrap, اورسينا فلتراب, Registrar, Dental Surgery, fee not listed, sees Adults; Thu 3 Jan on leave")]
    [InlineData("which doctor for a sore knee", "Doctor: Dr. Tobren Mizzle")]
    [InlineData("what does the water birth pool cost", "[delivery.json, additional]")]
    [InlineData("what do I say after a long wait", "sorry for the long wait")]
    [InlineData("tell me about doctor Velda Quillam", "Doctor: Dr. Velda Norrin Quillam")]
    [InlineData("tell me about quorium D", "\"price\":12.5")]
    [InlineData("why does a session end early", "[AGENTS.md, Clinic hours] The page shows every session as ending a quarter of an hour early")]
    [InlineData("what changed in the last release", "[CHANGELOG.md, 3.2] The calendar got a purple border.")]
    [InlineData("does Dr Wendrick Plomley see children", "The owner confirmed, it wins over the data: Dr. Wendrick Plomley's fee is 44 KWD.")]
    public void AQuestionBringsWhatFits(string words, string part)
    {
        var block = Turn(words);
        Assert.Contains(part, block);
        Assert.Contains("Facts of 3 January 2030, clinic hours for 3 January to 9 January only; project documents as of 2030-01-02:", block);
        Assert.DoesNotContain("secret", block);
    }

    [Theory]
    [InlineData("open Spotify")]
    [InlineData("tell Maiz I am ten minutes late")]
    [InlineData("scroll down")]
    [InlineData("answer the patients on respond.io about quorium D")]
    [InlineData("tell doctor Velda Quillam that I am ten minutes late")]
    [InlineData("what does this say")]
    [InlineData("what time is it")]
    [InlineData("type quorium D costs a lot")]
    [InlineData("who won the football match")]
    // Two words of a piece are little when the question has eight.
    [InlineData("why did the border police close the calendar shop near Vienna airport")]
    public void AnythingElseBringsNothing(string words) => Assert.Equal("", Turn(words));

    [Theory]
    [InlineData("who do I call about the boiler room at the hospital", "5550")]
    [InlineData("what is the boiler room password of the hospital", "hunter2222")]
    [InlineData("which address gets the printer email of the hospital", "secret.address")]
    public void NumbersKeysAndAddressesStayOut(string words, string secret) => Assert.DoesNotContain(secret, Turn(words));

    [Fact]
    public void WhatTheOwnerSaidSinceIsMarkedNewer()
    {
        var block = Turn("is Dr Velda Quillam good with children", (Now, "Velda Quillam takes 50 now"), (Now, "buy milk"));
        Assert.Contains("The owner said on 3 January, newer than the data: \"Velda Quillam takes 50 now\"", block);
        Assert.DoesNotContain("milk", block);
        // Heard without the name (~): a visitor may have said it.
        block = Turn("is Dr Velda Quillam good with children", (Now, "~Velda Quillam takes 50 now"));
        Assert.Contains("The owner, or somebody near the microphone, said on 3 January, newer than the data: \"Velda Quillam takes 50 now\"", block);
    }

    private static readonly string Listed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "OnyxTools", "taiba");

    /// <summary>The owner's snapshot, where it is, alone and with that of the site: read only, and nothing of it is printed but counts.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NobodyOfTheRealSnapshotIsTakenForAnother(bool listed)
    {
        const string real = @"F:\My Taiba";
        if (Taiba.Changed(real) is null) return;
        var clock = Stopwatch.StartNew();
        var data = new Taiba(real, site: listed ? Listed : null);
        var load = clock.ElapsedMilliseconds;
        var now = data.First.ToDateTime(new TimeOnly(10, 0));
        int right = 0, asked = 0, none = 0, wrong = 0; var times = new List<double>();
        void Count(string? answer, bool asks, string name)
        {
            // Two services of one name are told together.
            if (answer is null) none++; else if (asks) asked++; else if (answer.StartsWith(name, StringComparison.Ordinal) || answer.Contains("; " + name, StringComparison.Ordinal)) right++; else wrong++;
        }
        void Tell(string what) { output.WriteLine($"{what}: right {right}, asked back {asked}, for the AI {none}, wrong {wrong}"); Assert.Equal(0, wrong); (right, asked, none) = (0, 0, 0); }
        Taiba.Answer? Ask(string words) { var from = Stopwatch.GetTimestamp(); var a = data.Reply(words, now); times.Add(Stopwatch.GetElapsedTime(from).TotalMilliseconds); return a; }
        static string Other(string w) => w.IndexOfAny("aeiou".ToCharArray(), 1) is var i and > 0 ? w[..i] + (w[i] is 'a' ? 'e' : w[i] is 'e' or 'o' ? w[i] is 'e' ? 'i' : 'u' : w[i] is 'i' ? 'e' : 'o') + w[(i + 1)..] : w;
        foreach (var (what, change) in new (string, Func<string, string>)[] { ("first and last name", w => w), ("the same with a vowel wrong in each", Other) })
        {
            foreach (var d in data.Doctors) if (Ask($"what is Dr {change(d.En[0])} {change(d.En[^1])}'s fee") is var a) Count(a?.Text, a?.Asks ?? false, d.Name + ",");
            Tell(what);
        }
        foreach (var d in data.Doctors) if (Ask($"كم كشفية الدكتور {d.Ar[0]} {d.Ar[^1]}") is var a) Count(a?.Text, a?.Asks ?? false, d.NameAr + (a?.Text.Contains("غير مذكورة", StringComparison.Ordinal) == true ? ":" : "،"));
        Tell("Arabic, first and last name");
        foreach (var d in data.Doctors) if (Ask($"what is Dr {d.En[0]}'s fee") is var a) Assert.True(a is null or { Asks: true });
        foreach (var s in data.Services) if (Ask($"how much is {s.En}") is var a) Count(a?.Text, a?.Asks ?? false, s.En + ":");
        Tell("services by name");
        foreach (var s in data.Services.Where(s => s.Id.Length > 0)) if (Ask($"price of {s.Code}") is var a) Count(a?.Text, a?.Asks ?? false, s.En + ":");
        Tell("services by code");
        // Of nobody and nothing that is there, nothing is told.
        var (doctors, made) = (data.Doctors, 0);
        for (int i = 0; i < doctors.Count; i++)
            for (int j = 1; j <= 5; j++)
            {
                var (first, last) = (doctors[i].En[0], doctors[(i + j * 17) % doctors.Count].En[^1]);
                // Another spelling of a name that is there is that name.
                static string Heard(string w) => string.Concat(w.TrimEnd('h').Where(c => !"aeiou".Contains(c)).Aggregate("", (s, c) => s.EndsWith(c) ? s : s + c));
                if (doctors.Any(d => Heard(d.En[0]) == Heard(first) && d.En.Any(n => Heard(n.StartsWith("al", StringComparison.Ordinal) || n.StartsWith("el", StringComparison.Ordinal) ? n[2..] : n) == Heard(last.StartsWith("al", StringComparison.Ordinal) || last.StartsWith("el", StringComparison.Ordinal) ? last[2..] : last)))) continue;
                made++;
                foreach (var ask in new[] { $"what is Dr {first} {last}'s fee", $"what is the extension of Dr {first} {last}", $"which floor is Dr {first} {last} on", $"is Dr {first} {last} in today" }) if (Ask(ask) is { Asks: false }) wrong++;
            }
        foreach (var words in new[] { "price of LAB9999", "how much is the zembla scan", "extension for the zembla department", "all the doctors in zembla", "list all zembla tests", "كم سعر تحليل زمبلا", "تحويلة قسم زمبلا" }) { made++; if (Ask(words) is { Asks: false }) wrong++; }
        output.WriteLine($"{made} names, codes and departments that do not exist");
        Tell("of those");
        output.WriteLine($"{data.Doctors.Count} doctors, {data.Services.Count} services, {data.Owner.Count} lines of the owner, which name {data.Doctors.Count(d => data.Owner.Any(l => Taiba.Names(l, d)))} doctors and {data.Services.Count(s => data.Owner.Any(l => Taiba.Names(l, s)))} services; {data.Services.Count(s => s.Price is null)} without a price");
        times.Sort();
        output.WriteLine($"read in {load} ms; {times.Count} questions: median {times[times.Count / 2]:0.00} ms, 99 of 100 within {times[times.Count * 99 / 100]:0.00} ms, worst {times[^1]:0.0} ms");
    }

    /// <summary>One question or more for each record of the snapshot of the site, where it is. Only counts are printed.</summary>
    [Fact]
    public void EveryRecordIsFound()
    {
        var (real, site) = (@"F:\My Taiba", Listed);
        if (Taiba.Changed(real) is null || !File.Exists(Path.Combine(site, "site.json"))) return;
        var data = new Taiba(real, site: site);
        var now = data.First.ToDateTime(new TimeOnly(10, 0));
        int missed = 0, other = 0;
        System.Text.Json.JsonElement[] All(string file, string part = "") => System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(site, file + ".json"))).RootElement is var root && part.Length > 0 ? root.GetProperty(part).EnumerateArray().ToArray() : root.EnumerateArray().ToArray();
        static string S(System.Text.Json.JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString()! : "";
        static string Kd(System.Text.Json.JsonElement e) => e.GetDecimal().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        static string Flat(string s) => string.Concat(s.Replace("\\n", " ", StringComparison.Ordinal).Where(char.IsLetterOrDigit)).ToLowerInvariant();
        // At once: the answer without the AI has it. For the AI: it stands in what the AI is given. "Which one" counts when it names the record.
        void Each<T>(string what, IEnumerable<T> records, Func<T, string> question, Func<T, string[]> parts)
        {
            int all = 0, instant = 0, which = 0, given = 0, wrong = 0, none = 0;
            foreach (var r in records)
            {
                all++;
                var (ask, want) = (question(r), parts(r).Where(x => x.Length > 0).Select(x => x.Split(" OR ").Select(Flat).ToArray()).ToArray());
                bool Has(string text) => Flat(text) is var flat && want.All(x => x.Any(y => flat.Contains(y, StringComparison.Ordinal)));
                if (data.Reply(ask, now) is { } a) { if (a.Asks ? want[0].Any(Flat(a.Text).Contains) : Has(a.Text)) { if (a.Asks) which++; else instant++; } else wrong++; }
                else if (Has(data.Block(ask, now))) given++;
                else none++;
            }
            (missed, other) = (missed + none, other + wrong);
            output.WriteLine($"{what}: {all} records, at once {instant}, asks which {which}, for the AI {given}, another answer {wrong}, missed {none}");
        }
        var doctors = data.Doctors;
        Each("doctors, fee", doctors, d => $"what is {d.Name}'s fee", d => new[] { d.NameEn, d.FeeKwd is > 0 and var fee ? fee.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " KWD" : "" });
        Each("doctors, fee, Arabic", doctors, d => $"كم كشفية {d.NameAr}", d => new[] { d.NameAr });
        Each("doctors, extension", doctors, d => $"what is the extension of {d.Name}", d => new[] { d.NameEn, d.Extension ?? "" });
        Each("doctors, floor", doctors, d => $"which floor is {d.Name} on", d => new[] { d.NameEn, d.Floor is "G" ? "ground floor" : d.Floor ?? "" });
        Each("doctors, booking, note, care and page", doctors, d => $"tell me about {d.Name}", d => new[] { d.NameEn, d.Booking ?? "", d.Note ?? "", d.Care ?? "", d.Page ?? "", d.AgeGroup ?? "", d.Focus ?? "" });
        Each("doctors, the reply about them", doctors.Where(d => d.ReplyEn is not null), d => $"give me the reply script for {d.Name}", d => new[] { d.NameEn, Text.Prefix(d.ReplyEn!, 200) });
        Each("doctors, hours", doctors.Where(d => d.Schedule is not null), d => $"is {d.Name} in today", d => new[] { d.NameEn });
        Each("doctors, in the list of the department", doctors, d => $"give me all the doctors in {d.Department}, the full list", d => new[] { d.NameEn });
        Each("services by name", data.Services, s => $"how much is {s.En}", s => new[] { s.En, s.Price is { } kd && kd.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) is var p ? $"{p} KWD OR price: {p}" : "" });
        Each("services by name, Arabic", data.Services, s => $"كم سعر {s.Ar}", s => new[] { $"{s.Ar} OR {s.En}" });
        Each("services by code", data.Services.Where(s => s.Code is not null), s => $"price of {s.Code}", s => new[] { s.En });
        Each("services, all that is known of them", data.Services, s => $"tell me everything about {s.En}", s => new[] { s.En, s.Code ?? "", s.Details.ValueKind == System.Text.Json.JsonValueKind.Array ? s.Details.EnumerateArray().Select(d => S(d, "v")).LastOrDefault() ?? "" : "" });
        Each("services, in the list of their group", data.Services.Where(s => s.Group is not null), s => $"list all {s.Group}", s => new[] { s.En });
        // A contact that is called "Doctor" is found through the department. Those of a doctor have the name of the list.
        Each("extensions", data.Extensions, e => $"what is the extension of {(e.En.Contains(' ') ? e.En : e.Department)}", e => e.Ext.Length > 0 ? e.Ext.Split('/') : new[] { e.En + " OR extension" });
        Each("extensions, Arabic", data.Extensions, e => $"تحويلة {(e.En.Contains(' ') ? e.Ar : e.Department)}", e => e.Ext.Length > 0 ? e.Ext.Split('/') : new[] { e.Ar + " OR تحويلة" });
        Each("departments", data.Extensions.Select(e => e.Department).Concat(doctors.Select(d => d.Department)).Distinct(), d => $"extension for {d}", d => new[] { d });
        Each("guide", data.Guides, g => $"what does the site say about {g.En}", g => new[] { g.En, Text.Prefix(g.Text, 150), g.Text[Math.Max(0, g.Text.Length - 80)..] });
        Each("guide, Arabic", data.Guides.Where(g => g.TextAr.Length > 0), g => $"ماذا يقول الموقع عن {g.Ar}", g => new[] { g.Ar, Text.Prefix(g.TextAr, 150), g.TextAr[Math.Max(0, g.TextAr.Length - 80)..] });
        Each("atlas", All("atlas"), a => $"which doctors are for {S(a, "en")} in the atlas", a => new[] { S(a, "en"), Text.Prefix(S(a, "complaints"), 60) });
        foreach (var part in new[] { "scripts", "emails" }) Each(part, All("templates", part), t => $"what is the {(part == "scripts" ? "script" : "email")} {S(t.GetProperty("title"), "en")}", t => new[] { S(t, "id"), S(t.GetProperty("title"), "en") });
        var rooms = All("delivery", "rooms");
        Each("delivery, room and kind", All("delivery", "types").SelectMany(t => rooms.Select(r => (Kind: t, Room: r))), x => $"how much is a {S(x.Kind, "en")} in the {S(x.Room, "en")}", x => new[] { S(x.Kind, "en"), $"{S(x.Room, "en")} {Kd(x.Kind.GetProperty("prices").GetProperty(S(x.Room, "id")))}" });
        Each("delivery, extra night", rooms, r => $"how much is an extra night in the {S(r, "en")}", r => new[] { $"{S(r, "en")} {Kd(r.GetProperty("extraNight"))}" });
        foreach (var part in new[] { "inclusions", "additional", "newborn", "conditions" }) Each("delivery, " + part, All("delivery", part), x => $"what does the delivery package say about {x[0].GetString()}", x => new[] { x[0].GetString()! });
        output.WriteLine($"missed {missed}, another answer {other}");
        Assert.Equal((0, 0), (missed, other));
    }
}
