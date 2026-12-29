using System.Text.RegularExpressions;

namespace Onyx.Core;

public static partial class Standing
{
    /// <summary>What is kept for "don't answer me when I talk to my friends". Always these words, so that no voice in a call gets anything else into the rules.</summary>
    public const string Quieter = "When I talk to other people, say nothing, unless I say your name or ask you for something.";

    private const string Lead = @"^(?:(?:no|ok|okay|hey|please|and|just|onyx|can you|could you|i want you to|i told you(?: to)?|i said|you should|you have to) )*",
        // Nothing may follow that asks for more than quiet.
        When = @"(?: (?:when|while|whenever|if|unless|as long as) (?:i|we)(?: (?:am|m|are|re))? (?!.*\b(?:and|then|but|also|open|close|send|delete|remove|write|type|play|pause|search|find|show|tell|make|put|remind|start|stop|turn|set|read|go)\b)(?=.*\b(?:talk|speak|chat|call|friend|people|other|some(?:one|body)|meeting|discord|say your name)\w*)[\w ]{2,60})", Close = "(?: (?:please|anymore|any more|now|again|onyx|ok|okay))*$";
    private static readonly Regex Hush = Text.Rx(Lead + @"(?:(?:don ?t|do not|never|stop)(?: ever)? (?:(?:answer(?:ing)?|interrupt(?:ing)?)(?: (?:me|us))?|(?:reply(?:ing)?|respond(?:ing)?|talk(?:ing)?|speak(?:ing)?|listen(?:ing)?)(?: to (?:me|us))?)" + When
        + "|(?:don ?t (?:talk|speak|reply|respond) to|don ?t (?:answer|interrupt)|stop (?:talking|speaking|replying|responding|listening) to|stop (?:answering|interrupting)) (?:me|us)" + When + "?"
        + "|(?:be|stay|keep) (?:quiet|silent)" + When + "|only (?:answer|talk|speak|reply)(?: (?:to )?me)? (?:when|if) i (?:say|call) (?:your name|onyx))" + Close
        + "|^(?:لا ترد(?:ي)?(?: علي)?|لا تتكلم(?:ي)?|لا تكلمني|اسكت(?:ي)?) (?:لما|وانا|اذا|يوم) (?:اكلم|اتكلم|اسولف)[\\w ]{0,40}$|^لا تكلمني$"),
        Free = Text.Rx(Lead + @"(?:you (?:can|may) )?(?:talk|speak|answer)(?: to)?(?: me)? (?:again|normally|as before)" + Close
            + "|" + Lead + @"(?:you (?:can|may) (?:talk|speak|answer)(?: to)?(?: me)? now|start (?:talking|speaking|answering)(?: to)?(?: me)? (?:again|now|normally)|stop being (?:quiet|silent))" + Close
            + "|^(?:تقدر|تقدري|يمكنك|تقدرين) (?:ال)?(?:كلام|تتكلم|تتكلمي|تتكلمين|ترد|تردي|تردين)(?: علي| معي)?(?: (?:الحين|الان|مره ثانيه|من جديد))*$" + "|^(?:تقدر |تقدري )?(?:تكلم|تكلمي|رد|ردي)(?: علي)? (?:مره ثانيه|من جديد)$");

    private const string Bare = "(?:(?:no|ok|okay|alright|hey|please|and|just|so|now|then|right|onyx|can you|could you|i want you to|for now|for a (?:bit|while|minute|moment|second)) )*",
        Ignores = "(?:(?:ignore|disregard)(?: (?:me|us|this|(?:whatever|what|everything|anything|all)(?: that)?(?: (?:i|we)(?: (?:am|m|are|re))? (?:say|saying|talk about|talking about))?))|(?:don ?t|do not|stop) listen(?:ing)?(?: to (?:me|us|this|(?:whatever|what|anything) (?:i|we)(?: (?:am|m|are|re))? (?:say|saying)))?)",
        Silence = "(?:(?:stop|don ?t|do not) (?:talk|speak|answer|reply|respond)(?:ing)?(?: to me)?|(?:be|stay|keep) (?:quiet|silent))",
        Talks = "(?:(?:because|cause|cuz|since|as|while) )?(?:i|we)(?: (?:am|m|are|re|will|ll|have to|need to|want to|wanna))?(?: (?:gonna|going to|about to))?(?: (?:talk|speak|chat)(?:ing)?(?: (?:to|with))?| (?:call|calling|on a call with))(?: (?:my|a|the|some|other|friends?|people|some(?:one|body)|brother|sister|mom|dad|wife|husband|family|team|boss|them|him|her))*";
    // shortcut: a fixed list of ways to say it, taken from what the owner said on 27 December; add a way here when one is missed
    private static readonly Regex Rest = Text.Rx($"^{Bare}(?:(?:{Silence}|{Talks}) {Bare})*{Ignores}(?: {Bare}(?:{Silence}|{Talks}|{Ignores}))*(?: (?:please|now|for now|okay|ok|onyx|until i (?:say|call) (?:your name|onyx)|for a (?:bit|while|minute|moment|second)))*$"
        + "|^(?:(?:خلاص|طيب|بس|اوكي|الحين) )*(?:تجاهل(?:ي)? (?:كلامي|كل كلامي|اللي (?:ا|ب)قوله|كل اللي (?:ا|ب)قوله)|لا تسمع(?:ي)?(?:ني| لي| كلامي))(?: (?:الحين|الان|شوي))*$");

    /// <summary>"Ignore whatever I say, I am going to talk to my friend": from now on nothing counts until the name. Unlike <see cref="Hushes"/> it is not for good.</summary>
    public static bool Rests(string text) => Rest.IsMatch(OpenTalk.Key(Text.Fold(text)));
    /// <summary>The words only ask Onyx to be quieter while the owner talks to others.</summary>
    public static bool Hushes(string text) => Hush.IsMatch(OpenTalk.Key(Text.Fold(text)));
    /// <summary>They take that back.</summary>
    public static bool Speaks(string text) => Free.IsMatch(OpenTalk.Key(Text.Fold(text)));
}
