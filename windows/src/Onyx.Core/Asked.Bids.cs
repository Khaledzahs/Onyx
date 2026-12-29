using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>"Do it", said after Onyx left a step out and asked for just that.</summary>
public static partial class Asked
{
    private const string Kindly = "^(?:(?:yes|yeah|yep|ok|okay|and|so|then|just|please|نعم|اي|يلا|لو سمحت) )*", Ending = "(?: (?:please|now|for me|then|الحين|لو سمحت))*$",
        DoIt = "(?:go ahead(?: and)? )?do it|go ahead|please do|نفذ(?:ها|ه)?|سو(?:ها|ي?ه|يها)";
    private static readonly Regex Bid = Text.Rx(Kindly + "(?:" + DoIt + ")" + Ending),
        Wish = Text.Rx(Kindly + "(?:(?:can|could|will|would) you |you can )?(?:please |just )?(?:" + DoIt + "|do that|please)" + Ending),
        Plea = Text.Rx(Kindly + "(?:(?:can|could|will|would) you |you can )?(?:please |just )*please" + Ending);

    /// <summary>The whole breath is "do it", "go ahead" or "please do". "Yes", "sure" and "go on" are said to a friend all the time, so they are none.</summary>
    public static bool Bids(string text) => Bid.IsMatch(Once(Router.Key(Text.Fold(text))));

    /// <summary>For words that are surely for Onyx "can you do it" and "please" are a yes as well.</summary>
    public static bool Wants(string text) => Agrees(text) || Wish.IsMatch(Once(Router.Key(Text.Fold(text))));

    /// <summary>"Can you please", without what: the rest of the sentence may still come, so it is a yes only where nothing is lost by it. "Yes please" is a whole one.</summary>
    public static bool Pleads(string text) => Plea.IsMatch(Once(Router.Key(Text.Fold(text)))) && !Agrees(text);

    /// <summary>"Can you do it, Onyx?": the name comes last, and before it stands only such an order, or "you can talk again". Null: anything else, as "did you see Onyx do it" or "yes, Onyx".</summary>
    public static string? Called(string text) => OpenTalk.Before(text) is { } order && (Wish.IsMatch(Once(Router.Key(Text.Fold(order)))) || Standing.Speaks(order)) ? order : null;
}
