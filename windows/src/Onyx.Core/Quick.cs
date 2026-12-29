namespace Onyx.Core;

/// <summary>
/// The few spoken commands that need not wait for the end of the sentence. The list is closed: a command is on it only when it can be
/// taken back at once and no later word turns it into something else.
/// </summary>
public sealed class Quick
{
    private static readonly HashSet<string> Presses = new(StringComparer.Ordinal)
    {
        "pagedown", "pageup", "ctrl+tab", "ctrl+shift+tab", "volumeup", "volumedown", "volumemute", "nexttrack", "previoustrack", "playpause",
    };

    private readonly Router router = new();
    private HashSet<string> apps = new();

    /// <summary>The installed apps.</summary>
    public IEnumerable<string> Apps { set => apps = value.Select(Router.Key).ToHashSet(); }

    /// <param name="now">Seconds, on the clock that <see cref="Said"/> uses: "again" is a command only shortly after a scroll.</param>
    public bool Is(string words, double now) =>
        // After a comma or a word that needs more, the sentence goes on.
        // "Pause the video" can go on with "on YouTube", and then it is another player.
        OpenTalk.Pause(words) < 1 && !words.Contains("video", StringComparison.OrdinalIgnoreCase) && router.Peek(OpenTalk.Direct(words) ?? words, now) is Local.Steps { Items: [var step] } && Safe(step, Whole);

    /// <summary>These words were acted on.</summary>
    public void Said(string words, double now) => router.Match(OpenTalk.Direct(words) ?? words, now);

    /// <summary>The list itself. An app is on it when <paramref name="whole"/> says that its name is.</summary>
    public static bool Safe(Step step, Func<string, bool> whole) => step switch
    {
        Step.Scroll or Step.Glide => true,
        Step.Key k => Presses.Contains(string.Join("+", k.Keys)),
        Step.Open o => whole(o.Name),
        _ => false,
    };

    /// <summary>The exact name of an app, and no other app's name starts with it: "Find" may still become "Find My Device".</summary>
    private bool Whole(string name)
    {
        var key = Router.Key(name);
        return apps.Contains(key) && !apps.Any(a => a.StartsWith(key + " ", StringComparison.Ordinal));
    }
}
