using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Onyx.Core;

namespace Onyx.App;

/// <summary>The rest of the mouse, and the clipboard for a table.</summary>
internal partial interface IDesk
{
    /// <summary>Waits until the owner lets go of Ctrl, Alt, Shift and the Windows key, which would change what the mouse does.</summary>
    Task Free(CancellationToken token);
    void Tap(PointD at, Tap with, Pass? pass = null);
    void Move(PointD at);
    /// <summary>Goes there, waits <paramref name="rest"/> milliseconds, presses the left button and keeps it down until <see cref="Up"/>. A stop while it waits means no press.</summary>
    void Down(PointD at, int rest, CancellationToken token, Pass? pass = null);
    /// <summary>Lets go, after going <paramref name="back"/> when that is given. Never waits, never throws; nothing when no button is down.</summary>
    void Up(PointD? back = null);
    /// <summary>Pixels from a press to where Windows sees a drag.</summary>
    double Slop { get; }
    /// <summary>Two presses within this time, in milliseconds, and this many pixels are a double click.</summary>
    (int Ms, double Far) Twice { get; }
    /// <summary>Positive lines go right.</summary>
    Task Sideways(int lines, RectD window, CancellationToken token, Pass? pass = null);
    /// <summary>Takes the pointer into the window for a row of scrolls, which else take it there and back each time. Null: it was inside.</summary>
    (PointD Home, PointD At)? Into(RectD window, Pass? pass = null);
    /// <summary>And back, unless the owner moved it away from <paramref name="at"/>.</summary>
    void Home(PointD home, PointD at);
    /// <summary>The app whose window shows at a place, the desktop included.</summary>
    Front? Owner(PointD at);

    /// <summary>Reads what the owner has on the clipboard. The program it came from can take long to hand it over, so nothing else waits meanwhile.</summary>
    Task<Kept> Keep(CancellationToken token);
    /// <summary>Puts this text on the clipboard for one app, until <see cref="GiveBack"/> puts <paramref name="own"/> there again.</summary>
    void Lend(string text, Front to, Kept own, Pass? pass = null);
    /// <summary>How long ago the app last read it, in milliseconds. Null: not yet.</summary>
    double? Taken { get; }
    /// <summary>Puts back what the owner had there. Nothing when they copied something else meanwhile, or when nothing is lent.</summary>
    void GiveBack();
}

/// <summary>What the owner had on the clipboard, and Windows's number for that state of it.</summary>
internal sealed record Kept(uint Number, DataObject? Data);

internal sealed partial class RealDesk
{
    public Task Free(CancellationToken token) => Input.Ready(token);
    public void Tap(PointD at, Tap with, Pass? pass = null) => Input.Tap(at, with, pass);
    public void Move(PointD at) => Input.Move(at);
    public void Down(PointD at, int rest, CancellationToken token, Pass? pass = null) => Input.Down(at, rest, token, pass);
    public void Up(PointD? back = null) => Input.Up(back);
    public double Slop => Input.Slop;
    public (int Ms, double Far) Twice => Input.Twice;
    public Task Sideways(int lines, RectD window, CancellationToken token, Pass? pass = null) => Input.Scroll(lines, window, token, sideways: true, pass);
    public (PointD Home, PointD At)? Into(RectD window, Pass? pass = null) => Input.Aim(window, pass);
    public void Home(PointD home, PointD at) => Input.Home(home, at);
    public Front? Owner(PointD at) =>
        Of(Native.GetAncestor(Native.WindowFromPoint(new Native.POINT { X = (int)Math.Round(at.X), Y = (int)Math.Round(at.Y) }), Native.GA_ROOT));

    // ---- clipboard ---------------------------------------------------------------------------------------------

    [DllImport("user32.dll")] private static extern nint GetOpenClipboardWindow();
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();

    // What this asks of the clipboard. Fields, so that a check can run all the rest and never touches the owner's.
    internal static Func<IDataObject?> Owners = Clipboard.GetDataObject;
    internal static Func<uint> Number = GetClipboardSequenceNumber;
    internal static Action<IDataObject, bool> Put = Clipboard.SetDataObject;
    internal static Func<IDataObject, bool> Current = Clipboard.IsCurrent;
    internal static int KeepMs = 5000;

    /// <summary>
    /// A text that Windows fetches only when an app reads the clipboard, so Onyx knows when the paste has happened. Another program gets
    /// nothing: Windows keeps what one has read and gives it to the next without asking here again.
    /// </summary>
    private sealed class Lent(string text, Front to, Pass? pass) : IDataObject
    {
        // Windows then leaves it out of the clipboard history and does not send it to other devices.
        private static readonly string[] All = { DataFormats.UnicodeText, "ExcludeClipboardContentFromMonitorProcessing" };
        public long? Read { get; private set; }

        public object? GetData(string format, bool convert)
        {
            if (format != DataFormats.UnicodeText) return new MemoryStream(new byte[4]);
            // shortcut: a program that reads without naming its window counts as the app. With such a clipboard tool a page that takes longer than a second is not waited for.
            var reader = GetOpenClipboardWindow();
            if (!MayRead(reader == 0 ? null : Native.Pid(reader), Native.GetForegroundWindow(), to, pass)) throw new COMException("not for this window", unchecked((int)0x80040064));
            Read = Environment.TickCount64;
            return text;
        }

        public object? GetData(string format) => GetData(format, true);
        public object? GetData(Type format) => null;
        public bool GetDataPresent(string format, bool convert) => All.Contains(format);
        public bool GetDataPresent(string format) => All.Contains(format);
        public bool GetDataPresent(Type format) => false;
        public string[] GetFormats(bool convert) => All;
        public string[] GetFormats() => All;
        public void SetData(object data) { }
        public void SetData(string format, object data) { }
        public void SetData(Type format, object data) { }
        public void SetData(string format, object data, bool convert) { }
    }

    /// <summary>
    /// A paste that comes late must not land in another window of the same program: every page of a browser is one program, and the reader
    /// is a hidden window of it, so the window in front tells whose paste it is.
    /// </summary>
    /// <param name="reader">The program that reads. Null: it did not name its window.</param>
    internal static bool MayRead(int? reader, nint front, Front to, Pass? pass) =>
        pass is not { Live: false } && (reader is null || reader == to.Pid || reader == to.AppPid) && App.Front.Belongs(front, to.Hwnd);

    private (Lent Text, DataObject On, DataObject? Kept)? lent;
    public double? Taken => lent?.Text.Read is { } at ? Environment.TickCount64 - at : null;

    public async Task<Kept> Keep(CancellationToken token)
    {
        // Else the text of the last job would be kept as the owner's.
        GiveBack();
        if (lent is not null) throw Busy(new ExternalException("the last text is still there"));
        var read = new TaskCompletionSource<Kept>(TaskCreationOptions.RunContinuationsAsynchronously);
        // The clipboard answers only a thread of this kind.
        var thread = new Thread(() => { try { read.SetResult(Copy()); } catch (Exception e) { read.SetException(e); } }) { IsBackground = true, Name = "clipboard" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        try { return await read.Task.WaitAsync(TimeSpan.FromMilliseconds(KeepMs), token); }
        catch (TimeoutException) { throw new Miss("The app the owner copied from does not hand it over, and I will not lose it. Go on without fill."); }
        catch (ExternalException e) { throw Busy(e); }
    }

    private static Kept Copy()
    {
        for (var n = 0; n < 3; n++)
        {
            var was = Number();
            DataObject? kept = null;
            if (Owners() is { } now)
                foreach (var format in now.GetFormats(false))
                    // One format that its app cannot give any more must not cost the owner the others.
                    try
                    {
                        if (now.GetData(format, false) is not { } data) continue;
                        // A picture belongs to the thread that read it until it is frozen.
                        if (data is Freezable { IsFrozen: false } picture) picture.Freeze();
                        (kept ??= new DataObject()).SetData(format, data, false);
                    }
                    catch (Exception e) { Native.Log("keeping the clipboard", e); }
            // The number also counts when an app hands over what it had only promised. Then the second time it stays.
            if (Number() == was) return new(was, kept);
        }
        throw new ExternalException("the clipboard keeps changing");
    }

    private static Miss Busy(Exception e) { Native.Log("clipboard", e); return new("Another app holds the clipboard. Try the same fill again."); }

    public void Lend(string text, Front to, Kept own, Pass? pass = null)
    {
        // A job without the floor must not take the owner's clipboard either.
        Input.Mine(pass);
        if (Number() != own.Number) throw new Miss("The owner copied something just now. Try the same fill again.");
        try
        {
            var mine = new Lent(text, to, pass);
            var on = new DataObject(mine);
            Put(on, false);
            lent = (mine, on, own.Data);
        }
        catch (ExternalException e) { throw Busy(e); }
    }

    public void GiveBack()
    {
        if (lent is not { } l) return;
        try
        {
            if (Current(l.On)) { if (l.Kept is null) Clipboard.Clear(); else Put(l.Kept, true); }
            lent = null;
        }
        // Another program holds it. Until it lets go, the owner's own paste would give nothing.
        catch (ExternalException e) { Native.Log("giving the clipboard back", e); if (!again) Again(); }

        async void Again() { again = true; await Task.Delay(1000); again = false; GiveBack(); }
    }
    /// <summary><see cref="GiveBack"/> will be tried once more.</summary>
    private bool again;
}
