using Onyx.Core;

namespace Onyx.App;

/// <summary>Tells the speech engine which names to expect.</summary>
internal sealed partial class Main
{
    private IReadOnlyList<string> spokenApps = Array.Empty<string>();
    private IReadOnlyList<KnownName>? hintedNames;

    partial void StartHearing()
    {
        Engine.AppsLoaded += names => ui.BeginInvoke(() => { spokenApps = names; HearingChanged(); });
        // A word learned during a request is saved without Save(), as a new list.
        Engine.Changed += () => { if (!ReferenceEquals(hintedNames, Settings.Known.All)) HearingChanged(); };
        HearingChanged();
    }

    partial void HearingChanged()
    {
        hintedNames = Settings.Known.All;
        speech.Vocabulary = Hints.List(hintedNames.Select(n => n.Name).Concat(hintedNames.SelectMany(n => n.Called)).Prepend("Onyx"), spokenApps);
    }
}
