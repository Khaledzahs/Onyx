using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Onyx.Core;

namespace Onyx.App;

/// <summary>The opening over the dashboard, and the place where a file is dropped.</summary>
internal sealed partial class Deck
{
    private Boot? boot;
    /// <summary>What there is an opening for: pictures that may move, and colours that may glow.</summary>
    internal static bool Plays => Look.Motion() && !Look.Contrast();
    internal static string Version => typeof(Deck).Assembly.GetName().Version?.ToString(3) ?? "";

    /// <summary>Plays the opening over all of it.</summary>
    /// <returns>It opened onto the dashboard. Null: there is none.</returns>
    public Task? Opening()
    {
        if (!Plays || boot is not null || Content is not Grid all) return null;
        var built = new TaskCompletionSource();
        var mine = boot = new Boot(Version, Parts);
        mine.Opened += () => { built.TrySetResult(); if (ReferenceEquals(all, Content)) Reveal(); };
        mine.Over += () => { all.Children.Remove(mine); if (boot == mine) boot = null; };
        all.Children.Add(mine);
        mine.Play();
        return built.Task;
    }

    /// <summary>What the opening says is ready, as it is now.</summary>
    private IReadOnlyList<Boot.Part> Parts()
    {
        var (mic, hears, ai) = (main.Microphone, SpeechSetup.Status, main.Engine is { ClaudeReady: true });
        return
        [
            new("INTERFACE", "READY", true),
            new("ACCOUNT", ai ? "READY" : "CONNECTING", ai),
            // Every kind of step that a request can be made of.
            new("FEATURES", $"READY {features}", true),
            new("MICROPHONE", mic.Live ? "READY" : mic.Does switch { MicDoes.Muted => "MUTED", MicDoes.Paused => "PAUSED", MicDoes.Unavailable => "NOT FOUND", MicDoes.Ready => "READY", _ => "WAITING" }, mic.Live || mic.Does == MicDoes.Ready),
            new("VOICE LINK", hears.Active is not null ? "READY" : hears.Installing is not null ? "INSTALLING" : "NOT SET UP", hears.Active is not null),
        ];
    }
    private static readonly int features = typeof(Step).GetNestedTypes().Count(t => t.IsSubclassOf(typeof(Step)));

    /// <summary>The parts come in one after another, and their headings search for their letters.</summary>
    private async void Reveal()
    {
        FrameworkElement[] all = [.. left.Children.OfType<FrameworkElement>(), .. middle.Children.OfType<FrameworkElement>().Where(p => p == runs || p == chips), talked, command];
        foreach (var part in all) part.Opacity = 0;
        try
        {
            foreach (var part in all.Where(p => p.IsVisible))
            {
                Look.Come(part, left.Children.Contains(part) ? -46 : part == talked || part == command ? 46 : 0, 0.55);
                foreach (var c in Letters(part)) c.Search();
                await Task.Delay(75);
            }
        }
        // Whatever happens, nothing stays away.
        finally { foreach (var part in all) part.Opacity = 1; }
    }
    private static IEnumerable<Caps> Letters(DependencyObject of)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(of); i++)
        {
            var one = VisualTreeHelper.GetChild(of, i);
            if (one is Caps c) yield return c;
            foreach (var more in Letters(one)) yield return more;
        }
    }

    // ---- a file ------------------------------------------------------------------------------------------------------

    private const string Plus = "M9,3 L9,15 M3,9 L15,9", Page = "M4,2 L11,2 L14.5,5.5 L14.5,16 L4,16 Z M11,2 L11,5.5 L14.5,5.5";
    private Grid drop = null!;
    private Dashes edge = null!;
    private Caps dropSays = null!;
    private TextBlock dropName = null!, dropNote = null!;
    private Button dropAway = null!;
    /// <summary>A file is held over the window.</summary>
    private bool hovers;

    private Grid DropPart()
    {
        dropSays = new Caps("DROP A FILE · OR CLICK", 11) { HorizontalAlignment = HorizontalAlignment.Center };
        dropName = Text("", 12.5, Look.Shade("Live"));
        (dropName.TextWrapping, dropName.TextTrimming, dropName.HorizontalAlignment) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, HorizontalAlignment.Center);
        dropNote = Small("", 10.5);
        (dropNote.HorizontalAlignment, dropNote.TextTrimming) = (HorizontalAlignment.Center, TextTrimming.CharacterEllipsis);
        var zone = Press(new StackPanel { Children = { dropSays, dropName, dropNote } }, "Load a file", PickFile);
        (zone.Style, zone.MinHeight, zone.Height, zone.Padding, zone.ToolTip, zone.Background) = (Look.Style("Row"), 0, 44, new Thickness(28, 0, 28, 0), "Drop a file anywhere on this window, or click to choose one", Look.Shade("Fill"));
        dropAway = Press(Glyph.Of(Glyph.Shut, 12), "Take the file away", () => _ = main.Attach(null));
        (dropAway.Style, dropAway.HorizontalAlignment, dropAway.Margin, dropAway.Padding) = (Look.Style("Quiet"), HorizontalAlignment.Right, new Thickness(0, 0, 6, 0), new Thickness(0));
        return drop = new Grid { Margin = new Thickness(0, 0, 0, 8), Children = { zone, (edge = new Dashes()), dropAway } };
    }

    private void RefreshDrop(Engine e)
    {
        var file = e.FileLoaded;
        (dropSays.Visibility, dropName.Visibility) = file is null || hovers ? (Visibility.Visible, Visibility.Collapsed) : (Visibility.Collapsed, Visibility.Visible);
        dropSays.Text = hovers ? "LET GO TO LOAD IT" : "+ DROP A FILE · OR CLICK";
        dropSays.Foreground = hovers ? Look.Shade("Live") : Look.Accent;
        (dropName.Text, dropName.ToolTip) = (Path.GetFileName(file?.Path ?? ""), file?.Path);
        (dropNote.Text, dropNote.Foreground) = main.FileTrouble is { } no ? (no, Look.Warn) : file is null ? ("No file loaded", Look.Soft) : ($"{file.Size} · {(file.Text is null ? "I open it when you ask" : "ask me about it")}", Look.Soft);
        dropNote.ToolTip = dropNote.Text;
        dropAway.Visibility = file is null ? Visibility.Collapsed : Visibility.Visible;
        edge.Of = hovers || file is not null ? Look.Shade("Live") : Look.Shade("Edge");
    }

    /// <summary>The file can be let go anywhere on the window.</summary>
    private void Drops()
    {
        AllowDrop = true;
        static string? One(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files ? files[0] : null;
        void Lit(bool on) { if (on == hovers) return; hovers = on; if (main.Engine is { } e) RefreshDrop(e); }
        // Also over the box to type in, which would take only text.
        PreviewDragOver += (_, e) => { var it = One(e); if (it is null) return; e.Effects = DragDropEffects.Copy; e.Handled = true; Lit(true); };
        PreviewDragLeave += (_, _) => Lit(false);
        PreviewDrop += (_, e) => { Lit(false); if (One(e) is not { } file) return; e.Handled = true; _ = main.Attach(file); };
    }

    private void PickFile()
    {
        var pick = new Microsoft.Win32.OpenFileDialog { Title = "Load a file into Onyx", CheckFileExists = true };
        if (pick.ShowDialog(this) == true) _ = main.Attach(pick.FileName);
    }
}
