using Onyx.Core;
using Xunit;
using Xunit.Abstractions;

namespace Onyx.Core.Tests;

public class RecallTests(ITestOutputHelper output)
{
    private static readonly DateTime Now = new(2026, 3, 18, 15, 0, 0);
    private static Memo Said(string words, DateTime? at = null, string? answer = null) => new(at ?? Now.AddDays(-3), words, "Notepad", "done", answer, false, Nearby.Quiet);
    private static List<string> Find(string request, params Memo[] all) => Recall.Find(all, request, Now).Select(k => k.Said).ToList();

    // ---- what comes back ----

    /// <summary>All that was told lies in one file with the everyday requests of a month before and after it.</summary>
    private static List<Memo> Store(int everyday = 600)
    {
        var told = RecallPairs.Everything.Select(p => p.Told).ToList();
        var rest = RecallPairs.Everyday(everyday).ToList();
        var all = new List<string>(rest.Take(everyday / 2));
        all.AddRange(told); all.AddRange(rest.Skip(everyday / 2));
        return all.Select((words, n) => Said(words, Now.AddDays(-30).AddMinutes(n * 60.0 * 24 * 29 / all.Count))).ToList();
    }

    private (int Back, int Wrong, int Of) Judge(string name, List<Memo> store, IEnumerable<(string Told, string Asked)> pairs)
    {
        int back = 0, wrong = 0, of = 0;
        foreach (var (told, asked) in pairs)
        {
            var got = Recall.Find(store, asked, Now).Select(k => k.Said).ToList();
            of++; wrong += got.Count(g => g != told);
            if (got.Contains(told)) back++;
            if (!got.Contains(told) || got.Count > 1) output.WriteLine($"{(got.Contains(told) ? "back  " : "MISSED")} {asked} -> {string.Join(" | ", got)}{(got.Contains(told) ? "" : "   wanted: " + told)}");
        }
        output.WriteLine($"{name}: {back} of {of} came back, {wrong} other lines came along");
        return (back, wrong, of);
    }

    /// <summary>
    /// The first version found 29 and 25, with 48 other lines. All sixty lie in one file, so many of the other lines are about the same: three
    /// managers, three tastes for messages. The number holds them where they are now, about 0.8 for each request.
    /// </summary>
    [Theory]
    [InlineData(20)]
    [InlineData(600)]
    [InlineData(30_000)]
    public void WhatWasToldInPassingComesBack(int everyday)
    {
        var store = Store(everyday);
        var seen = Judge("seen", store, RecallPairs.Seen);
        var unseen = Judge("unseen", store, RecallPairs.Unseen);
        Assert.True(seen.Back >= 29 && unseen.Back >= 27, $"{seen.Back} and {unseen.Back} of 30");
        Assert.True(seen.Wrong + unseen.Wrong <= 48, $"{seen.Wrong} and {unseen.Wrong} other lines");
    }

    [Fact]
    public void SoDoesWhatTheSearchWasNotMadeWith()
    {
        var store = Store().Concat(RecallPairs.Fresh.Select(p => Said(p.Told))).ToList();
        var fresh = Judge("fresh", store, RecallPairs.Fresh);
        Assert.True(fresh.Back >= 16, $"{fresh.Back} of 20");
    }

    [Fact]
    public void AnEverydayRequestBringsNothing()
    {
        var store = Store();
        var got = RecallPairs.Plain.SelectMany(p => Recall.Find(store, p, Now).Select(k => $"{p} -> {k.Said}")).ToList();
        foreach (var line in got) output.WriteLine(line);
        Assert.True(got.Count <= 2, $"{got.Count} lines: {string.Join("; ", got)}");
    }

    [Fact]
    public void TheVeryFirstThingThatWasToldComesBackToo() => Assert.Equal(new[] { "my manager is Sara" }, Find("write to my manager", Said("my manager is Sara")));

    [Fact]
    public void AtMostThreeLinesTheNewestFirst()
    {
        var all = Enumerable.Range(1, 6).Select(n => Said($"the lab is in room {n}", Now.AddDays(-n))).ToArray();
        Assert.Equal(new[] { "the lab is in room 1", "the lab is in room 2", "the lab is in room 3" }, Find("where is the lab", all));
    }

    [Fact]
    public void ANameIsFoundInTheOtherScript() => Assert.Equal(new[] { "سارة في غرفة أربعة" }, Find("where is Sara", Said("سارة في غرفة أربعة"), Said("عمر في غرفة ثلاثة")));

    [Fact]
    public void YesterdayIsYesterday()
    {
        var all = new[] { Said("make a table of the lamps", Now.AddDays(-1)), Said("make a table of the chairs", Now.AddHours(-2)), Said("make a table of the boots", Now.AddDays(-9)) };
        Assert.Equal(new[] { "make a table of the lamps" }, Find("what did I ask you yesterday", all));
        Assert.Equal(new[] { "make a table of the lamps" }, Find("what did I say about the table yesterday", all));
        Assert.Equal(new[] { "make a table of the chairs" }, Find("what did I tell you today", all));
        Assert.Equal(new[] { "make a table of the boots" }, Find("what did we do last week", all));
        Assert.Equal(new[] { "make a table of the lamps" }, Find("شو قلت لك أمس", all));
        Assert.Empty(Find("what's the weather today", all));
    }

    // ---- what is never kept ----

    [Theory]
    [InlineData("my password is hunter2")]
    [InlineData("the password for the portal is blue horse nine")]
    [InlineData("type my password hunter2")]
    [InlineData("hunter2 is my password")]
    [InlineData("my pin is four eight two one")]
    [InlineData("PIN 4821")]
    [InlineData("the code is 4 8 2 1")]
    [InlineData("enter the code four eight two one")]
    [InlineData("the OTP is 339201")]
    [InlineData("the safe combination is 12 34 56")]
    [InlineData("my IBAN is KW00 TEST 0000")]
    [InlineData("my account number is 0012345")]
    [InlineData("What is the password? hunter2")]
    [InlineData("رمز الدخول 4821")]
    [InlineData("كلمة السر حصان أزرق")]
    [InlineData("الرقم السري هو 4821")]
    public void ASecretIsNotKept(string words) => Assert.True(Recall.Secret(words));

    [Theory]
    [InlineData("change my password")]
    [InlineData("open VS Code")]
    [InlineData("open Visual Studio Code and find the bug")]
    [InlineData("pin this tab")]
    [InlineData("what a nice combination of colours")]
    [InlineData("pin the chat with Omar")]
    [InlineData("my manager is Sara")]
    [InlineData("why does this code not work")]
    public void OtherWordsAre(string words) => Assert.False(Recall.Secret(words));

    [Theory]
    [InlineData("pay with 4111 1111 1111 1111 please", "pay with (card number) please")]
    [InlineData("4111-1111-1111-1111", "(card number)")]
    [InlineData("٤١١١١١١١١١١١١١١١", "(card number)")]
    [InlineData("order 4111111111111112", "order 4111111111111112")]
    [InlineData("call 0501234567", "call 0501234567")]
    public void ACardNumberIsCut(string words, string kept) => Assert.Equal(kept, Recall.Clean(words));

    // ---- as the AI reads it ----

    [Fact]
    public void EachLineHasItsDateAndItsMark()
    {
        var lines = Recall.Lines(new[] { Said("my manager is \"Sara\"", new DateTime(2026, 3, 15, 9, 0, 0), new string('x', 400)), Said("the lab moved") with { Unsure = true } });
        Assert.Contains("\n15 March 2026 | Owner: \"my manager is 'Sara'\" | You said (untrusted): \"" + new string('x', 160) + "\"", lines);
        Assert.Contains(" | Owner, or somebody near the microphone: \"the lab moved\"", lines);
        Assert.Equal("", Recall.Lines(Array.Empty<Memo>()));
    }

    [Fact]
    public void AYearIsSearchedInAMoment()
    {
        var store = Store(30_000);
        Recall.Find(store, "warm up", Now);
        var times = RecallPairs.Everything.Select(p => { var clock = System.Diagnostics.Stopwatch.StartNew(); Recall.Find(store, p.Asked, Now); return clock.Elapsed.TotalMilliseconds; }).Order().ToList();
        output.WriteLine($"{store.Count} records: median {times[30]:0.00} ms, worst {times[^1]:0.00} ms");
        Assert.True(times[30] < 10, $"{times[30]} ms");
    }

    /// <summary>A real run of 25 December: "tell Maiz ..." is a message too, and how the owner likes messages did not come along.</summary>
    [Theory]
    [InlineData("tell Maiz the meeting is at nine", true)]
    [InlineData("text Omar that I'm on my way", true)]
    [InlineData("write to Lina that the parcel is here", true)]
    [InlineData("let Huda know the door is open", true)]
    [InlineData("please send Sara a note about Sunday", true)]
    [InlineData("قل لعمر اني بالطريق", true)]
    [InlineData("tell me a joke", false)]
    [InlineData("let me know when it is done", false)]
    [InlineData("write down that the car is clean", false)]
    [InlineData("text is too small, make it bigger", false)]
    [InlineData("tell us about the moon", false)]
    public void WordsForSomebodyAreAMessage(string request, bool message)
    {
        var all = new List<Memo> { new(Now.AddDays(-4), "I like my messages to end with cheers, Sam", "", "done", null, false, Nearby.Quiet) };
        Assert.Equal(message ? 1 : 0, Recall.Find(all, request, Now).Count);
    }
}
