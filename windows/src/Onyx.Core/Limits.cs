namespace Onyx.Core;

/// <summary>How many jobs, and every time that several jobs at once depend on, in milliseconds. The checks pass small values, so none of them waits for real.</summary>
/// <param name="MaxJobs">Jobs that run at the same time. One more waits until one ends.</param>
/// <param name="PauseMs">The owner touched no key, button or wheel for this long: a turn on the floor may begin.</param>
/// <param name="BusyPauseMs">The same while a message box of theirs holds text they have not sent.</param>
/// <param name="RestMs">The same for a job that has the floor to itself, before its next step.</param>
/// <param name="SpokenMs">Words said this short a time ago, with no key since, need no pause.</param>
/// <param name="StepMs">One step of a turn on the floor. A long text gets more, by its length.</param>
/// <param name="SlackMs">What the watchdog gives a step beyond its own limit.</param>
/// <param name="WindowMs">How long a new browser window may take to show.</param>
/// <param name="FreshHoldMs">How long the other jobs start no turn of the AI while a new request waits for its first line.</param>
/// <param name="NoAnswerMs">A turn of the AI without a line for this long ends its job.</param>
/// <param name="DoneMs">How long a job that ended can still be meant by "it" or "the sheet".</param>
/// <param name="AgainMs">The same sentence within this time is a repeat and no second request.</param>
/// <param name="RestOfMs">How long a sentence that breaks off waits for its rest. It is longer while they speak.</param>
/// <param name="PlainMs">In a call "do it" without the name counts this long after Onyx asked for it.</param>
/// <param name="TalkMs">In a call the owner is still talking to Onyx for this long after it did or answered something.</param>
/// <param name="AiAgainMs">How long a request whose AI failed twice waits before it asks for the last time.</param>
/// <param name="AskedMs">How long an open question holds back a reminder that is due, and what Mega found.</param>
/// <param name="CheckAgainMs">When the AI did not answer the check at the start, it is checked again after this long, then each time after twice as long.</param>
public sealed record Limits(int MaxJobs = 4, int PauseMs = 1000, int BusyPauseMs = 3000, int SpokenMs = 3000, int SlackMs = 1000,
    int WindowMs = 8000, int FreshHoldMs = 2000, int NoAnswerMs = 45_000, int DoneMs = 600_000, int AgainMs = 10_000, int StepMs = 20_000, int RestMs = 1000, int RestOfMs = 5000, int PlainMs = 30_000, int TalkMs = 60_000, int AiAgainMs = 600, int AskedMs = 30_000, int CheckAgainMs = 30_000);
