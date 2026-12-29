using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Onyx.Core;

namespace Onyx.App;

/// <summary>Which AI thinks for it, who pays for it, and what it may see.</summary>
internal sealed partial class HudPages
{
    private static readonly ModelKind[] Kinds = { ModelKind.Claude, ModelKind.Api, ModelKind.Local };
    private TextBlock claude = null!;
    private Button install = null!;
    /// <summary>The line "The AI in use" of this page. The welcome has its own, and none here.</summary>
    private Border? aiState;
    private readonly List<Caps> inUse = new();

    private StackPanel MindPage()
    {
        var goes = Note("The text you are working on goes to the AI you chose. Password fields and password managers never do. Your voice never leaves this PC.");
        goes.Margin = new Thickness(0, 14, 0, 0);
        var (cards, form) = AiChoice();
        aiState = AiState();
        return Page(Part("Who thinks", cards), new Side(0.5, Part("Set it up", aiState, form), Part("What it sees", SeesLine("When names are not enough, the AI may ask for one picture of the window or the screen. It is never saved, and password managers are blacked out. Close a web page that shows passwords first."), goes)));
    }

    private Border SeesLine(string words) => Ruled(Switch("Let it see the screen", Note(words), settings.Pictures, on => { settings.Pictures = on; Keep(); }));

    /// <summary>How the AI in use is, a fresh look at it, and how to get Claude when it is not there.</summary>
    private Border AiState()
    {
        claude = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 20, Margin = new Thickness(0, 4, 0, 0) };
        install = Press("How to install Claude Code", () => Apps.Shell("https://code.claude.com/docs/en/setup"));
        install.Margin = new Thickness(0, 12, 0, 0);
        return Line("The AI in use", new StackPanel { Children = { claude, install } }, Press("Check again", () => _ = main.Engine.CheckClaude()));
    }

    /// <summary>Three cards, always in this order. Claude works at once; another one is used only after "Use this AI", and only then its fields are here.</summary>
    private (Cards Row, ContentControl Form) AiChoice()
    {
        inUse.Clear();
        var row = new Cards { Margin = new Thickness(-6, 0, -6, -8) };
        var form = new ContentControl { Focusable = false };
        var cards = new List<RadioButton>();
        var all = new[] { ("Claude", "CLAUDE", "The best at it. It uses your Claude plan or your API key."), ("With an API key", "API KEY", "Any other server, billed to your key."), ("On this PC", "ON THIS PC", "Ollama or LM Studio. Only drawing still asks Claude.") };
        for (var i = 0; i < all.Length; i++)
        {
            var (n, (name, head, about)) = (i, all[i]);
            var used = new Caps("IN USE", 12, Look.Accent) { Margin = new Thickness(0, 10, 0, 0) };
            inUse.Add(used);
            var card = new RadioButton
            {
                GroupName = "onyx-ai", IsChecked = Kinds[i] == settings.Model.Kind, Style = Look.Style("Card"), Margin = new Thickness(6, 0, 6, 12),
                Content = new StackPanel { Children = { new Caps(head, 17), new TextBlock { Text = about, TextWrapping = TextWrapping.Wrap, LineHeight = 20, Margin = new Thickness(0, 9, 0, 0) }, used } },
            };
            AutomationProperties.SetName(card, name);
            AutomationProperties.SetHelpText(card, about);
            card.Checked += (_, _) =>
            {
                Fill(Kinds[n]);
                if (Kinds[n] == ModelKind.Claude && settings.Model.Kind != ModelKind.Claude) UseAi(new ModelChoice(ModelKind.Claude));
            };
            cards.Add(card);
            row.Children.Add(card);
        }
        Arrows(cards, Key.Left, Key.Right);
        Arrows(cards, Key.Up, Key.Down);
        void Fill(ModelKind kind) => form.Content = kind == ModelKind.Claude ? PaidBy() : OtherAi(kind);
        Fill(settings.Model.Kind);
        return (row, form);
    }

    /// <summary>Beside one another, and with Windows's largest text below one another.</summary>
    private sealed class Cards : UniformGrid
    {
        protected override Size MeasureOverride(Size room)
        {
            Columns = room.Width < 540 ? 1 : 3;
            return base.MeasureOverride(room);
        }
    }

    private void UseAi(ModelChoice choice)
    {
        settings.Model = choice;
        Keep();
        main.Engine.ChangeBrains();
    }

    private void RefreshAi()
    {
        var e = main.Engine;
        // While all is well the card says "in use", and that is enough. The welcome keeps its line.
        if (aiState is not null) aiState.Visibility = e.ClaudeReady || Checking ? Visibility.Collapsed : Visibility.Visible;
        claude.Text = e.Claude;
        install.Visibility = settings.Model.Kind != ModelKind.Claude || e.ClaudeReady || Checking ? Visibility.Collapsed : Visibility.Visible;
        claude.Foreground = e.ClaudeReady || Checking ? Look.Soft : Look.Warn;
        for (var i = 0; i < inUse.Count; i++) inUse[i].Visibility = Kinds[i] == settings.Model.Kind ? Visibility.Visible : Visibility.Hidden;
    }

    /// <summary>Claude on the owner's plan, or billed to their API key. The plan counts at once, the key only after "Use this key".</summary>
    private Border PaidBy()
    {
        var paid = new ModelChoice(ModelKind.Claude, ModelChoice.ClaudeApi);
        var problem = Note("");
        problem.Foreground = Look.Warn;
        problem.Visibility = Visibility.Collapsed;
        var key = new KeyPart(this, () => paid.KeyName, _ => "Billed to your Claude Console credit. The key is kept encrypted on this PC.");
        var use = Press("Use this key", () =>
        {
            problem.Visibility = Visibility.Collapsed;
            try { key.Save(); UseAi(paid); }
            catch (Exception e) when (e is BrainError or OnyxError) { (problem.Text, problem.Visibility) = (e.Message, Visibility.Visible); }
            key.Clean();
        });
        use.Style = Look.Prominent;
        use.Margin = new Thickness(0, 14, 0, 0);
        var fields = new StackPanel { Children = { key, use, problem }, Visibility = settings.Model.Paid ? Visibility.Visible : Visibility.Collapsed };
        var by = Chips("paid", new[] { "My Claude plan", "My API key" }, settings.Model.Paid ? 1 : 0, i =>
        {
            fields.Visibility = i == 1 ? Visibility.Visible : Visibility.Collapsed;
            if (i == 0 && settings.Model.Paid) UseAi(new ModelChoice(ModelKind.Claude));
        });
        foreach (RadioButton chip in by.Children) chip.Margin = new Thickness(8, 4, 0, 4);
        return Line("Paid by", null, by, fields);
    }

    /// <summary>The box for the API key of one server: saved, forgotten, and never left on the screen.</summary>
    private sealed class KeyPart : StackPanel
    {
        private readonly PasswordBox box = new();
        private readonly TextBlock note = Note("");
        private readonly Button forget;
        private readonly Func<string?> server;
        private readonly Func<bool, string> words;

        public KeyPart(HudPages window, Func<string?> server, Func<bool, string> words)
        {
            (this.server, this.words) = (server, words);
            forget = Press("Forget the key", () =>
            {
                if (server() is not { } name) return;
                Secrets.Store.Delete(name);
                Show();
                // The sessions that run were given the key when they started.
                if (window.settings.Model.Kind != ModelKind.Local && window.settings.Model.KeyName == name) window.main.Engine.ChangeBrains();
            });
            forget.Margin = new Thickness(0, 10, 0, 0);
            foreach (var part in new UIElement[] { Above("API key", box), note, forget }) Children.Add(part);
            Show();
        }

        private string? Saved => server() is { } name ? Secrets.Store.Get(name) : null;

        /// <summary>The key that was typed, or else the one that is saved.</summary>
        public string? Value => box.Password.Trim() is { Length: > 0 } typed ? typed : Saved;

        public void Save()
        {
            if (box.Password.Trim() is { Length: > 0 } typed) Secrets.Store.Set(server()!, typed);
            if (Saved is null) throw new BrainError("Type the API key first.");
        }

        /// <summary>Saved or refused, the key does not stay on screen.</summary>
        public void Clean() { box.Clear(); Show(); }

        public void Show()
        {
            note.Text = words(Saved is not null);
            forget.Visibility = Saved is null ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>The server, the model and the key of an AI that is not Claude. Nothing of it counts before "Use this AI".</summary>
    private Border OtherAi(ModelKind kind)
    {
        var saved = settings.Model.Kind == kind ? settings.Model : new ModelChoice(kind);
        var presets = ModelChoice.Presets.Where(p => p.Kind == kind).ToList();
        var address = new TextBox { Text = saved.Address.Length > 0 ? saved.Address : presets[0].Address };
        var model = new TextBox { Text = saved.Model, Tag = "Its name, as the server spells it" };
        var strong = new TextBox { Text = saved.Strong, Tag = "The same model" };
        var sees = Switch("This model accepts pictures", null, saved.Sees, _ => { });
        sees.Margin = new Thickness(0, 18, 0, 0);
        var found = new ComboBox { MaxDropDownHeight = 320 };
        var foundRow = Above("Models on this server", found);
        foundRow.Visibility = Visibility.Collapsed;
        var problem = Note("");
        problem.Foreground = Look.Warn;
        problem.Visibility = Visibility.Collapsed;

        ModelChoice Choice() => new(kind, address.Text.Trim(), model.Text.Trim(), strong.Text.Trim()) { Sees = sees.IsChecked == true };
        void Say(string? wrong) { problem.Text = wrong ?? ""; problem.Visibility = wrong is null ? Visibility.Collapsed : Visibility.Visible; }
        var key = kind == ModelKind.Api ? new KeyPart(this, () => Choice().KeyName, has => has ? "A key for this server is saved. Type a new one only to replace it." : "No key for this server yet. It is kept encrypted on this PC and goes only to this server.") : null;

        async void List()
        {
            Say(null);
            try
            {
                var c = Choice();
                var all = await ServerSession.Models(c.Server(), key?.Value);
                found.Items.Clear();
                foreach (var name in all) found.Items.Add(new ComboBoxItem { Content = name });
                foundRow.Visibility = all.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
                if (all.Count == 0) Say("The server has no models.");
                else if (model.Text.Length == 0) found.SelectedIndex = 0;
            }
            catch (Exception e) { if (e is not (BrainError or OnyxError)) Native.Log("list models", e); Say(e is BrainError or OnyxError ? e.Message : "The server did not list its models."); }
        }

        void Use()
        {
            Say(null);
            try
            {
                var c = Choice();
                c.Server();
                if (c.Model.Length == 0) throw new BrainError("Choose a model first.");
                key?.Save();
                UseAi(c);
            }
            catch (Exception e) when (e is BrainError or OnyxError) { Say(e.Message); }
            key?.Clean();
        }

        found.SelectionChanged += (_, _) => { if (found.SelectedItem is ComboBoxItem { Content: string name }) model.Text = name; };
        var servers = Chips("server", presets.Select(p => p.Name).ToArray(), presets.FindIndex(p => p.Address == address.Text), i => address.Text = presets[i].Address);
        address.TextChanged += (_, _) =>
        {
            for (var i = 0; i < presets.Count; i++) ((RadioButton)servers.Children[i]).IsChecked = presets[i].Address == address.Text.Trim();
            foundRow.Visibility = Visibility.Collapsed;
            key?.Show();
        };
        var form = new StackPanel { Children = { servers, Above("Server address", address) } };
        if (key is not null) form.Children.Add(key);
        foreach (var part in new UIElement[] { Above("Model", model), foundRow, Above("Model for hard requests", strong), sees }) form.Children.Add(part);
        var use = Press("Use this AI", Use);
        use.Style = Look.Prominent;
        use.Margin = new Thickness(0, 0, 10, 0);
        form.Children.Add(new WrapPanel { Margin = new Thickness(0, 18, 0, 0), Children = { use, Press("List the models", List) } });
        form.Children.Add(problem);
        var goes = Note("Claude still plans every picture you ask it to draw. " + (kind == ModelKind.Local
            ? "Everything else stays on this PC. A small model is slower and makes more mistakes than Claude."
            : "What you say, the names on screen and the text you are working on go to this server, and it bills your key."));
        goes.Margin = new Thickness(0, 14, 0, 0);
        form.Children.Add(goes);
        return Ruled(form);
    }
}
