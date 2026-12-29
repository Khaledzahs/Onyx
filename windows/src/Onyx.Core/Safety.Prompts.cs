using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>
/// The message box of another AI's app. A text there is a draft until Return sends it. The same apps have a terminal, so the box is known by
/// the name that Windows gives it, and any other box, one without a name too, keeps the rules of a terminal.
/// </summary>
public static partial class Safety
{
    private static readonly Regex Assistants = new(@"(?i)^(claude|chatgpt)(\.exe)?$", O);
    // shortcut: the English names of today; add what the app calls its box when that changes, one story each.
    private static readonly Regex PromptBox = new(@"(?i)^\W*((write|type|enter) (your|a) (prompt|message)( to (claude|chatgpt))?|(reply to|message|ask|chat with|talk to) (claude|chatgpt)|ask anything|how can (i|claude|chatgpt) help( you)?( today)?)\W*$", O);

    /// <summary>The message box of an AI's app, by what Windows says of it.</summary>
    public static bool Prompt(Target? field, string bundle) => field is { Role: "field" or "textarea" } && Assistants.IsMatch(bundle) && PromptBox.IsMatch(field.Says);

    /// <summary>One plain line. "!" and "/" at the start make a command of it there.</summary>
    private static bool Draft(string text) => !text.EnumerateRunes().Any(Hidden) && text.TrimStart() is { Length: > 0 } t && t[0] is not ('!' or '/');
}
