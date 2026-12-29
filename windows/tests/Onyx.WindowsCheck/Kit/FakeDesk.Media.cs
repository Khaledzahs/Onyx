using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>Players and volumes of the scripted PC. An order is written in <see cref="Did"/> as "Pause spotify", "Seek msedge 130" and "volume msedge 35".</summary>
internal sealed partial class FakeDesk
{
    /// <summary>The players that Windows knows, in its order. The play key goes to the first one, whatever it does.</summary>
    public List<Player> Plays { get; } = new();
    /// <summary>Programs with a sound, and "" for the PC.</summary>
    public Dictionary<string, (double Level, bool Muted)> Volumes { get; } = new() { [""] = (50, false) };
    /// <summary>A player that says yes to every order and does nothing.</summary>
    public bool Lazy { get; set; }
    /// <summary>What comes back instead of the players: a failure, or a task that never ends.</summary>
    public Task<IReadOnlyList<Player>>? NoService { get; set; }
    /// <summary>The same instead of a yes when a player is told something.</summary>
    public Task<bool>? NoAnswer { get; set; }
    /// <summary>What YouTube answers. Null: nothing in time.</summary>
    public string? Page { get; set; }
    /// <summary>How often the results were asked for.</summary>
    public List<string> Asked { get; } = new();

    /// <summary>A real player that the check started itself, and the desk that orders it. Null: the scripted ones above.</summary>
    public (IDesk Desk, string Title)? Real { get; set; }

    public async Task<IReadOnlyList<Player>> Players() => Real is { } r ? (await r.Desk.Players()).Where(p => p.Title == r.Title).ToList() : await Listed();
    private Task<IReadOnlyList<Player>> Listed() => NoService ?? Task.FromResult(Read<IReadOnlyList<Player>>(() => Plays.ToList()));
    Player? IDesk.Now(Player p) => Real is { } r ? r.Desk.Now(p) : Read(() => Plays.Find(o => o.App == p.App && o.Title == p.Title));

    public Task<bool> Give(Player p, Play order, double at = 0)
    {
        if (Real is { } r) return r.Desk.Give(p, order, at);
        if (NoAnswer is { } no) return no;
        Do(order == Play.Seek ? $"Seek {p.App} {at:0}" : $"{order} {p.App}", () =>
        {
            var i = Plays.FindIndex(o => o.App == p.App && o.Title == p.Title);
            if (Lazy || i < 0) return;
            Plays[i] = order switch { Play.Pause => Plays[i] with { Playing = false }, Play.Play => Plays[i] with { Playing = true }, Play.Seek => Plays[i] with { At = at }, _ => Plays[i] };
        });
        return Task.FromResult(true);
    }

    public (double Level, bool Muted)? Loud(string? app) => Read<(double, bool)?>(() => Volumes.TryGetValue(app ?? "", out var v) ? v : null);
    public void Loud(string? app, double? level, bool muted) => Do(level is { } to ? $"volume {app ?? "PC"} {to:0}" : $"{(muted ? "mute" : "unmute")} {app ?? "PC"}", () => Volumes[app ?? ""] = (level ?? Volumes[app ?? ""].Level, muted));
    public Task<string?> Results(string words) { lock (gate) Asked.Add(words); return Task.FromResult(Page); }
}
