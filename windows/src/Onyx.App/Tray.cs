using static Onyx.App.Native;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace Onyx.App;

/// <summary>The icon in the notification area. Its menu is made anew each time it opens (<see cref="TrayMenu"/>).</summary>
internal sealed class Tray : IDisposable
{
    private readonly Main main;
    private readonly Action type, settings, quit;
    private readonly Forms.NotifyIcon icon;
    private readonly Drawing.Icon image = Load(), ember = Draw(true), filmed = Draw(films: true);
    private TrayMenu? menu;
    private string? typeCombo, trouble;

    /// <param name="main">For the two modes and the mute.</param>
    public Tray(Main main, Action type, Action settings, Action quit)
    {
        this.main = main; this.type = type; this.settings = settings; this.quit = quit;
        // The tray is the first thing the app builds, so the windows after it start in the right colours.
        Look.Reread();
        Look.Follow();
        icon = new Forms.NotifyIcon { Text = "Onyx", Icon = image, Visible = true };
        // The keyboard (Win+B, then the menu key) arrives here as a right click too.
        icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) main.OpenDeck(); else if (e.Button == Forms.MouseButtons.Right) Open(); };
    }

    private void Open()
    {
        menu?.Leave();
        menu = new TrayMenu(new(typeCombo, main.Microphone, trouble), main.Settings.OpenMic, on => { main.SetOpenMic(on, "the tray"); return main.Microphone; },
            main.Settings.Muted, () => main.SetMuted(!main.Settings.Muted, "the tray"), type, settings, quit, main.MarkMissed);
        menu.OpenAt(GetCursorPos(out var p) ? p : default);
    }

    /// <summary>Updates the menu with the real keys, and a line when something does not work.</summary>
    public void SetText(string? typeCombo, string? trouble)
    {
        this.typeCombo = typeCombo; this.trouble = trouble;
        Show();
    }

    private bool films;
    /// <summary>A red dot on the icon for as long as the camera is on, whatever else is open.</summary>
    public void Films(bool on) { films = on; Show(); }

    private bool records;
    /// <summary>The same dot for as long as a test session is recorded.</summary>
    public void Records(bool on) { records = on; Show(); }

    private void Show()
    {
        icon.Icon = films || records ? filmed : trouble is null ? image : ember;
        icon.Text = (records ? "Onyx: recording a test session" : films ? "Onyx: the camera is on" : "Onyx") + (trouble is null ? "" : films || records ? ", and something needs a look" : ": something needs a look");
    }

    /// <summary>The app icon in every size Windows asks for. Drawn here only when the resource is missing.</summary>
    private static Drawing.Icon Load()
    {
        try
        {
            using var stream = typeof(Tray).Assembly.GetManifestResourceStream("Onyx.ico");
            if (stream is not null) return new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
        }
        catch (Exception e) { Log("tray icon", e); }
        return Draw();
    }

    /// <summary>The handle from GetHicon is copied into a managed icon and then freed.</summary>
    private static Drawing.Icon Draw(bool wrong = false, bool films = false)
    {
        using var bmp = Mark(Forms.SystemInformation.SmallIconSize.Width, wrong);
        if (films)
        {
            using var g = Drawing.Graphics.FromImage(bmp);
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.FillEllipse(Drawing.Brushes.Red, bmp.Width * 0.5f, bmp.Height * 0.5f, bmp.Width * 0.48f, bmp.Height * 0.48f);
        }
        var handle = bmp.GetHicon();
        try
        {
            using var borrowed = Drawing.Icon.FromHandle(handle);
            return (Drawing.Icon)borrowed.Clone();
        }
        finally { DestroyIcon(handle); }
    }

    /// <summary>The mark (<see cref="Onyx.App.Mark"/>) on a round dark ground, for a light taskbar would swallow it. Onyx.ico holds this drawing in every size.</summary>
    internal static Drawing.Bitmap Mark(int size, bool wrong = false)
    {
        var bmp = new Drawing.Bitmap(size, size, Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Drawing.Graphics.FromImage(bmp);
        g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.PixelOffsetMode = Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        using var ground = new Drawing.SolidBrush(Drawing.Color.FromArgb(0x02, 0x0F, 0x15));
        g.FillEllipse(ground, 0, 0, size, size);
        var (half, reach) = (size / 2.0, size * (size < 24 ? 0.48 : 0.43));
        foreach (var (x, y, r, light) in App.Mark.Dots(size))
        {
            using var dot = new Drawing.SolidBrush(Drawing.Color.FromArgb((int)(255 * light), wrong ? Drawing.Color.FromArgb(0xFF, 0xB6, 0x5C) : Drawing.Color.FromArgb(0x4F, 0xDC, 0xF7)));
            g.FillEllipse(dot, (float)(half + (x - r) * reach), (float)(half + (y - r) * reach), (float)(2 * r * reach), (float)(2 * r * reach));
        }
        return bmp;
    }

    public void Dispose()
    {
        try
        {
            menu?.Leave();
            icon.Visible = false;
            icon.Dispose();
            image.Dispose();
            ember.Dispose();
            filmed.Dispose();
        }
        catch (Exception e) { Log("tray", e); }
    }
}
