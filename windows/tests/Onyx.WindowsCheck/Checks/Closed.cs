using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>
/// The owner, 24 December: "I need it fully open if I activate the handsfree button. Otherwise I will use the capslock to talk." So while
/// hands-free is off the microphone hears nothing at all: no name, no stop and no answer, whatever people, films and songs say near it.
/// </summary>
internal static class Closed
{
    internal static readonly string[] Said = """
        open the window
        open Discord
        open the mail please
        can you open the door
        could you close the browser
        close this tab
        close it
        send it to him
        send it
        send it now
        yes send it
        send her the money tomorrow
        play the next one
        play some music
        play it again
        pause
        pause it
        resume
        mute
        unmute
        louder
        turn it up
        turn it down a bit
        turn off the light
        volume down
        next song
        skip this one
        scroll down
        scroll up a little
        go back
        go home
        refresh
        save it
        delete it
        delete all the files
        press enter
        press delete
        click accept
        click pay now
        buy it
        order now while it lasts
        call Omar
        call me later
        tell him I'm late
        tell Maiz I will be there at seven
        ask her if she is coming
        write it down
        write her that I will come
        remind me to call my mother at six
        set a timer for ten minutes
        search for running shoes
        google it
        show me the way
        show me your phone
        take a screenshot
        take a picture of us
        read it to me
        translate this please
        make it blue
        make the title bigger
        add a column for the date
        change it to Tuesday
        move it to the left
        copy that
        type hello world
        lock the PC
        restart your PC bro
        shut it down
        install it again
        draw a beautiful cat
        draw me something
        stop the music
        stop answering
        stop the car
        stop the sheet one
        don't send anything
        do it
        do that again
        just do it
        go on
        keep going
        try again
        undo
        what time is it
        what is the weather today
        what did she say
        what is on this picture
        what do you think
        what are you doing
        who is that
        who wrote this
        where are you
        where is my phone
        when does it start
        why not
        why did you do that
        how are you
        how much is it
        how far is the moon
        how do you spell that
        is it raining
        is anybody there
        are you there
        are you listening
        are you still listening to me
        can you hear me
        do you want tea
        did you see the game last night
        have you eaten
        should we go
        shall we go and eat
        which one
        hello
        hello there
        hi
        hey
        hey you
        good morning
        good night everybody
        bye
        see you tomorrow
        thank you
        thanks a lot
        thank you very much
        please
        sorry
        yes
        yeah
        yep
        no
        nope
        okay
        okay okay
        right
        sure
        of course
        maybe later
        the first one
        the second one
        the budget file
        both of them
        all of them
        neither
        um
        uh huh
        hmm
        oh
        wow
        nice
        cool
        no it should say Tuesday
        no I mean the other one
        no not that
        actually leave it
        instead of that take this
        then send it
        and then close it
        I love you baby
        never gonna give you up
        let it go
        we will rock you
        hold me closer
        and then he went home
        I am your father
        may the force be with you
        we have to get out of here
        get down now
        drop the weapon
        put your hands up
        follow that car
        you can't handle the truth
        computer open the doors
        Alexa play some music
        hey Siri call mum
        okay Google what time is it
        Jarvis wake up
        Alex open the door
        Alex
        Unix is an operating system
        Unix
        annex the building
        on X there is a new post
        on X open the first post
        on its way home the bus broke down
        on its own it does not work
        on it
        on Monday we open again
        phoenix is hot in the summer
        tonics are good for you
        iconic
        honestly I do not know
        honest
        once more please
        onions are in the fridge
        only if you want to
        the Onyx ring is beautiful
        I bought an onyx ring
        did you ask Onyx about it
        no rush take your time
        rush hour was terrible today
        rush open Discord
        dive into the report
        we could go there tomorrow
        it was quite cold in the morning
        he said he would come on Friday
        the text is too small
        that is not what I meant
        I will open the shop later
        I have to buy milk and eggs
        the meeting is moved to Thursday
        wait for Sara
        that's enough rows
        go to sleep
        stop listening to him
        breaking news from the capital tonight
        subscribe and hit the bell
        and now the weather for the weekend
        thirty percent off everything today
        افتح ديسكورد
        افتح الباب
        سكر الباب
        ارسلها له
        ارسلها الحين
        شغل موسيقى
        شغل الاغنية اللي بعدها
        وش هذا
        كم الساعة
        شلونك
        السلام عليكم
        هلا والله
        شكرا
        ايه
        لا
        نعم
        طيب
        لا ترد عليهم
        قول له اني بتأخر
        وين مفتاح السيارة
        تعال هنا
        روح نام
        رش الماي على الزرع
        راشد افتح الباب
        """.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static readonly string[] Named = { "Onyx", "Onyx.", "hey Onyx", "Onyx, open Discord", "Onyx, stop", "Onyx, stop listening", "Onyx, what is the weather today", "stop", "stop everything", "وقف", "اونيكس" };

    private static FakeDesk Desk() => new(new("Notepad", "notepad.exe", new Target("textarea", "Text editor"), new Target("button", "Accept")), new FakeWindow("Discord", "discord.exe"));

    private static readonly (string Name, int Count, Func<ScriptedBrain> Brain, Func<OpenMicChecks.Room, Task> Set)[] States =
    {
        ("nothing runs", Said.Length, () => new(_ => "done"), _ => Task.CompletedTask),
        ("a request runs", 40, () => new(_ => ScriptedBrain.Hangs), async r => { await r.Rig.Do(e => e.Heard("write a poem about the sea")); await r.Rig.Until(e => e.Running && r.Rig.Brain.Turns.Count == 1, "the request to run"); }),
        ("after its question", 40, () => new(_ => "ask \"The budget file or the meeting notes?\""), r => r.Rig.Say("open the thing from yesterday")),
        ("it speaks", 40, () => new(_ => "done"), r => { r.Speaking = (true, "It is at three on the second floor, and Sara brings the contracts."); return Task.CompletedTask; }),
    };

    public static async Task Run(Headless on)
    {
        foreach (var state in States)
            await on.Story($"hands-free is off, {state.Name}: {Named.Length + state.Count} sentences, with its name and without, and not one is even read", async () =>
            {
                using var room = await OpenMicChecks.Room.Open(Desk(), state.Brain(), on: false);
                await state.Set(room);
                await room.Quiet(1);
                var rows = LogRows.All().Count;
                Task<string> Looks() => room.Rig.Get(e => $"{e.Requests} requests, {LogRows.All().Count - rows} in the log, {room.Rig.Brain.Turns.Count} AI turns, {room.Did.Count} steps, shown {room.Rig.Shown.Count}, told {room.Rig.Told.Count}, "
                    + $"pill “{e.Status}” {e.Visible} {e.Phase}, question “{e.Question}”, runs {e.Running}, open {room.Settings.OpenMic}, dot {room.Status}, talking {room.Mic.Talking}, read {room.Reads}");
                var before = await Looks();
                room.Traces.Clear();
                Expect(room.Status is null && room.Reads == 0, "at the start: " + before);
                // Every sound has a loudness of its own, so few words are enough to tell that none is read.
                foreach (var said in Named.Concat(Said.Take(state.Count)))
                {
                    await room.Say(said, 0.9);
                    var now = await Looks();
                    Expect(room.Traces.Count == 0 && now == before, $"“{said}”: {string.Join("; ", room.Traces)}\n  before: {before}\n  now:    {now}");
                }
                Expect(room.Kept < 1.2, $"{room.Kept:0.0} s of the talk were kept");
                // The switch opens it at once, and then it needs no name.
                room.Speaking = (false, "");
                await room.Rig.Do(e => e.Stop());
                room.Settings.OpenMic = true;
                await room.Quiet(1);
                Expect(room.Status == "Listening", "it does not open: " + room.Status);
                await room.Say("what is the weather today");
                await room.Rig.Until(_ => room.Asked.Any(a => a == "what is the weather today"), "the request without the name");
            });
    }
}
