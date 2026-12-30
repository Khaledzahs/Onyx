using System.Windows.Threading;
using Onyx.Core;
using static Onyx.App.Native;

namespace Onyx.App;

/// <summary>The dashboard and the camera.</summary>
internal sealed partial class Main
{
    private Deck? deck;
    public Sight? Sight { get; private set; }
    /// <summary>How loud Onyx speaks at this moment, and how loud it hears the owner, 0 to 1.</summary>
    public double Loud => overlay?.Loudness() ?? 0;
    public double Heard => overlay?.Heard ?? 0;

    /// <summary>The places of the console, or the welcome of the first launch. Null: nobody has opened one of them yet.</summary>
    private HudPages? pages;

    /// <summary>The tray icon and a second start: the console, wherever it was. Until the welcome is done, that.</summary>
    public void OpenDeck() { if (Settings.Welcomed) Bring(); else OpenWelcome(); }

    /// <summary>Goes to a place of the console or to one of its pages, from wherever the owner is.</summary>
    public void OpenPage(string name) { if (Bring() is { } console) { Page(name); console.Go(pages!.Place); } }

    private void OpenWelcome()
    {
        if (Bring() is not { } console) return;
        if (pages is not { Welcomes: true }) { pages?.Close(); pages = new HudPages(this, true); }
        // From a place, if one shows.
        console.Go(null);
        console.Lay(pages);
    }

    /// <summary>The welcome is done, and the sphere is there.</summary>
    public void Welcomed() => deck?.Go(null);

    private Deck? Bring()
    {
        // The second-start signal can arrive before Start has built the parts.
        if (Engine is null) return null;
        if (deck is null)
        {
            deck = new Deck(this);
            deck.Activated += (_, _) => { if (pages is { IsVisible: true }) pages.Back(); };
            deck.StateChanged += (_, _) => { if (deck?.WindowState == System.Windows.WindowState.Minimized) pages?.Leave(false); else if (pages is { IsVisible: true }) pages.Back(); Badges(); };
            deck.PreviewKeyDown += (_, e) => pages?.Pressed(e);
            // At the end of Onyx too, which closes its windows before anything else.
            deck.Closing += (_, _) => pages?.Close();
            deck.Closed += (_, _) => { (deck, pages) = (null, null); Badges(); Redraw(); };
        }
        deck.Bring();
        Badges();
        return deck;
    }

    /// <summary>A place to lay into the console (<see cref="Deck.Go"/>). It is one control for all of them, so each keeps its tab and what stands in its boxes.</summary>
    internal System.Windows.FrameworkElement Page(string place)
    {
        if (pages is null or { Welcomes: true }) { pages?.Close(); pages = new HudPages(this, false); }
        pages.Go(place);
        return pages;
    }

    /// <summary>A button of a page went to another place: the console goes along.</summary>
    internal void Follow(string place) { if (deck is not null && deck.Place != place) deck.Go(place); }

    /// <summary>A switch of the dashboard that a page has too: the page shows it as well.</summary>
    internal void Toggled(Action change) { change(); Save(); pages?.Again(); Redraw(); }

    /// <summary>Written on the dashboard. What it is about is the app that was in front before.</summary>
    public void Typed(string text) => Engine.Edited(text);

    /// <summary>Everything stops, the voice too.</summary>
    public void StopAll() { if (Engine.Running || Engine.Listening || Engine.Question is not null) Engine.Halt(); else Engine.Stop(); Hush("stop"); }

    private bool ready;
    /// <summary>The greeting is over, so what came due while Onyx was off can be told. After 20 seconds in any case.</summary>
    private async void Ready()
    {
        for (var n = 0; n < 100 && (hello is not null || opens || voice is { Free: false }); n++) await Task.Delay(200);
        ready = true;
    }

    // ---- the camera ----------------------------------------------------------------------------------------------

    private void StartSight()
    {
        Sight = new Sight(Settings);
        Sight.Changed += () => ui.BeginInvoke(() => { deck?.Refresh(); tray?.Films(Sight.On); });
        Sight.Back += () => ui.BeginInvoke(() => { if (voice is { Free: true } v) _ = v.Notify("Welcome back."); });
        Sight.Signed += (sign, tip) => ui.BeginInvoke(() => Signed(sign, tip));
        Watch();
    }

    public void SetSight(bool on)
    {
        AppLog.Info("camera", on ? "wanted" : "not wanted");
        Settings.Sight = on;
        Settings.Save();
        Watch();
        Tells(on ? "Camera switched on" : "Camera switched off");
    }

    /// <summary>The camera runs while the owner wants it and is there: not on the lock screen and not while the PC sleeps.</summary>
    private void Watch() { if (Sight is { } s) _ = s.Turn(Settings.Sight && !Away); }
    /// <summary>The PC is locked or asleep.</summary>
    public bool Away => locked || asleep;

    /// <summary>The hand on the pointer: where its tip was, whether it holds the button, and since when.</summary>
    private (HandSign Sign, PointD Tip) hand;
    private bool pressed;
    /// <summary>A hand crosses the screen without leaving the picture. And a tremble moves nothing.</summary>
    private const double Reach = 1.7, Still = 0.004;
    /// <summary>One picture without the hand does not drop what it carries. And with no pictures at all the button does not stay down.</summary>
    private DispatcherTimer? letGo;
    private void Drop() { letGo?.Stop(); if (!pressed) return; pressed = false; Input.Up(); }

    private void Signed(HandSign sign, PointD tip)
    {
        // As if there were no hand, so that a button that is down still comes up.
        if (!Settings.HandMouse && sign is HandSign.Fist or HandSign.Point or HandSign.Pinch or HandSign.Two) sign = HandSign.None;
        try
        {
            if (sign is HandSign.Pinch) {
                letGo ??= new(TimeSpan.FromMilliseconds(300), DispatcherPriority.Input, (_, _) => Drop(), ui);
                letGo.Stop(); letGo.Start();
            }
            // Another sign is meant; none can be a picture that failed.
            else if (sign is not HandSign.None) Drop();
            var was = hand;
            hand = (sign, tip);
            switch (sign)
            {
                case HandSign.Palm when Engine.Running || Engine.Listening || Engine.TheyTalk || Speaking.Now: AppLog.Info("hand", "stop"); StopAll(); break;
                case HandSign.Thumb when Engine.Question is not null && !Engine.AsksToDelete: AppLog.Info("hand", "yes"); Engine.Heard("yes"); break;
                case HandSign.Fist: Switch(!Settings.OpenMic, "a hand sign"); break;
                case HandSign.Point or HandSign.Pinch or HandSign.Two:
                {
                    // The owner's own hand is at work, so a request waits as it does for the mouse.
                    Engine.Touched(false);
                    // The button that is down is a job's: it lets go by itself in a moment.
                    if (sign == HandSign.Pinch && !pressed && Input.Holding) break;
                    if (sign == HandSign.Pinch && !pressed) { Input.Down(Input.Pointer, 0, CancellationToken.None); pressed = true; }
                    // From the first picture of a sign on only its movement counts.
                    if (was.Sign != sign) break;
                    var (x, y) = (tip.X - was.Tip.X, tip.Y - was.Tip.Y);
                    if (Math.Abs(x) + Math.Abs(y) < Still) { hand.Tip = was.Tip; break; }
                    if (sign == HandSign.Two) { Input.Wheel(-y * 30); break; }
                    var all = System.Windows.Forms.SystemInformation.VirtualScreen;
                    var one = System.Windows.Forms.Screen.FromPoint(new((int)Input.Pointer.X, (int)Input.Pointer.Y)).Bounds;
                    Input.Move(new(Math.Clamp(Input.Pointer.X + x * Reach * one.Width, all.Left, all.Right - 1), Math.Clamp(Input.Pointer.Y + y * Reach * one.Height, all.Top, all.Bottom - 1)));
                    break;
                }
            }
        }
        // An app that runs as administrator refuses it.
        catch (OnyxError e) { Log("hand", e); }
    }
}
