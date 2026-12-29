namespace Onyx.Core.Tests;

// The time marks of a request: which fields of its row in timings.jsonl are past them.
public class BudgetTests
{
    private static IReadOnlyList<string> Over(params (string Field, object? Value)[] row) => Budget.Over(row.ToDictionary(f => f.Field, f => f.Value));

    [Fact]
    public void NothingIsPastAMarkItJustMeets()
    {
        Assert.Empty(Over(("read1_ms", 270), ("read2_ms", 450), ("words_ms", 800), ("brain_first_ms", 3306), ("first_action_ms", 3320), ("sent_ms", 3300), ("done_ms", 4300)));
        Assert.Equal(new[] { "read1_ms", "read2_ms", "brain_first_ms", "sent_ms", "done_ms" },
            Over(("read1_ms", 271), ("read2_ms", 451), ("words_ms", 800), ("brain_first_ms", 3307), ("first_action_ms", 9000), ("sent_ms", 3301), ("done_ms", 4302)));
    }

    [Fact]
    public void ALongPauseIsNotTheEnginesFault()
    {
        // "Tell Maiz that" waits 2.2 s for the rest. The AI, the send and the instant step count from the words.
        Assert.Empty(Over(("words_ms", 2200), ("brain_first_ms", 4700), ("sent_ms", 4700)));
        Assert.Empty(Over(("words_ms", 2200), ("first_action_ms", 2300)));
    }

    [Fact]
    public void AStepWithoutTheAiMustFollowTheWordsAtOnce()
    {
        Assert.Empty(Over(("words_ms", 450), ("brain_first_ms", null), ("first_action_ms", 550)));
        Assert.Equal(new[] { "first_action_ms" }, Over(("words_ms", 450), ("brain_first_ms", null), ("first_action_ms", 551)));
    }

    [Fact]
    public void AGuessThatWasUsedMustPayOff()
    {
        Assert.Empty(Over(("words_ms", 800), ("early", "dropped"), ("brain_first_ms", 2801)));
        Assert.Empty(Over(("words_ms", 800), ("early", "used"), ("brain_first_ms", 2800)));
        Assert.Equal(new[] { "brain_first_ms" }, Over(("words_ms", 800), ("early", "used"), ("brain_first_ms", 2801)));
    }

    [Fact]
    public void ATypedRequestCountsFromItsWordsAndAMissingTimeIsNotLate()
    {
        Assert.Empty(Over());
        Assert.Empty(Over(("read1_ms", null), ("words_ms", null), ("brain_first_ms", 2506), ("sent_ms", null), ("done_ms", 60_000)));
        Assert.Equal(new[] { "brain_first_ms" }, Over(("words_ms", null), ("brain_first_ms", 2507)));
    }
}
