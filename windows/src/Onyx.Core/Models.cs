using System.Text.Json;
using System.Text.Json.Serialization;

namespace Onyx.Core;

public enum ModelKind { Claude, ChatGpt, Local, Api }

/// <summary>Saves the kind as "claude", "chatgpt", "local" or "api", the same words the Mac app writes.</summary>
public sealed class ModelKindConverter : JsonConverter<ModelKind>
{
    public override ModelKind Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetString() switch
    {
        "claude" => ModelKind.Claude,
        "chatgpt" => ModelKind.ChatGpt,
        "local" => ModelKind.Local,
        "api" => ModelKind.Api,
        _ => throw new JsonException("Unknown model kind."),
    };

    public override void Write(Utf8JsonWriter writer, ModelKind value, JsonSerializerOptions options) => writer.WriteStringValue(value switch
    {
        ModelKind.Claude => "claude",
        ModelKind.ChatGpt => "chatgpt",
        ModelKind.Local => "local",
        _ => "api",
    });
}

/// <summary>
/// Where the app layer keeps API keys, one per server. Core never touches credential storage.
/// On Windows the app keeps them in a file that only this Windows user can read (DPAPI).
/// </summary>
public interface ISecretStore
{
    string? Get(string server);
    void Set(string server, string secret);
    void Delete(string server);
}

/// <summary>Which AI plans the requests that simple commands cannot handle.</summary>
public sealed record ModelChoice
{
    [JsonPropertyName("kind"), JsonConverter(typeof(ModelKindConverter))] public ModelKind Kind { get; set; }
    [JsonPropertyName("address")] public string Address { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    /// <summary>Takes over for hard requests. Empty means the same model.</summary>
    [JsonPropertyName("strong")] public string Strong { get; set; } = "";
    /// <summary>A local or paid model that reads pictures. Most local ones do not, so the owner says so. Claude always can.</summary>
    [JsonPropertyName("sees")] public bool Sees { get; set; }

    internal const string NoModel = "Choose an AI model first.";

    /// <summary>The address of a Claude choice that is paid with the owner's API key. Without an address it uses their plan.</summary>
    public const string ClaudeApi = "https://api.anthropic.com";

    /// <summary>Claude, billed to an API key and not to the plan.</summary>
    [JsonIgnore]
    public bool Paid => Kind == ModelKind.Claude && Address.Length > 0;

    public ModelChoice() { }

    public ModelChoice(ModelKind kind, string address = "", string model = "", string strong = "")
    {
        Kind = kind; Address = address; Model = model; Strong = strong;
    }

    /// <summary>Plans started while the owner is still talking. Each one costs usage, or slows a local model down.</summary>
    [JsonIgnore]
    public int EarlyPlans => Kind switch { ModelKind.Claude => Paid ? 1 : 3, ModelKind.ChatGpt or ModelKind.Api => 1, _ => 0 };

    public static readonly IReadOnlyList<(string Name, ModelKind Kind, string Address)> Presets = new[]
    {
        ("Ollama", ModelKind.Local, "http://localhost:11434/v1"), ("LM Studio", ModelKind.Local, "http://localhost:1234/v1"),
        ("OpenAI", ModelKind.Api, "https://api.openai.com/v1"), ("OpenRouter", ModelKind.Api, "https://openrouter.ai/api/v1"),
        ("Gemini", ModelKind.Api, "https://generativelanguage.googleapis.com/v1beta/openai"),
    };

    /// <summary>
    /// The server to call. "Local" must be this PC, and any other server must be encrypted,
    /// because the names on screen go there.
    /// </summary>
    public Uri Server()
    {
        if (!Uri.TryCreate(Address.Trim(), UriKind.Absolute, out var url) || url.Host.Length == 0 || url.UserInfo.Length > 0
            || url.Query.Length > 0 || url.Fragment.Length > 0)
            throw new BrainError("That server address is not valid.");
        var host = url.Host.ToLowerInvariant();
        var scheme = url.Scheme.ToLowerInvariant();
        var here = host is "localhost" or "127.0.0.1" or "::1" or "[::1]";
        if (Kind == ModelKind.Local && !here) throw new BrainError("A local model must run on this PC, at localhost.");
        if (!(scheme == "https" || (scheme == "http" && here))) throw new BrainError("The server address must start with https.");
        // Windows tries ::1 first for "localhost" and takes 2 s to give up. Ollama and LM Studio listen on 127.0.0.1.
        return scheme == "http" && host == "localhost" ? new UriBuilder(url) { Host = "127.0.0.1" }.Uri : url;
    }

    /// <summary>What the owner calls a server: the name of its preset, else its address.</summary>
    public static string ServerName(Uri server) =>
        Presets.FirstOrDefault(p => new ModelChoice(p.Kind, p.Address).Server().Authority == server.Authority).Name ?? "The AI server " + server.Authority;

    /// <summary>Keys are saved per server, so a key never goes to another one.</summary>
    [JsonIgnore]
    public string? KeyName
    {
        get
        {
            try { var u = Server(); return u.Host.ToLowerInvariant() + (u.IsDefaultPort ? "" : ":" + u.Port); }
            catch (BrainError) { return null; }
        }
    }

    /// <summary>A wrong choice throws here and not when a session is made. A server answers several turns at once, so it has one quick session.</summary>
    /// <summary>The quick model for talk alone: with these instructions it knows no step.</summary>
    public IBrain Talker(string folder, string instructions, string? key) => Kind == ModelKind.Claude
        ? new ClaudeSession(Quick, true, folder, instructions: instructions, key: Paid ? key : null)
        : new ServerSession(Server(), Model, key, Kind == ModelKind.Local, instructions: instructions);
    private const string Quick = "claude-sonnet-5-6";

    public Brains Brains(string folder, IReadOnlyList<string> apps, string? key, Humour humour = Humour.Unhinged)
    {
        switch (Kind)
        {
            case ModelKind.Claude:
                if (Paid && key is null) throw new BrainError("Type the API key first.");
                var paid = Paid ? key : null;
                var said = Prompt.Instructions(apps, humour);
                return new(() => new ClaudeSession(Quick, true, folder, instructions: said, key: paid), () => new ClaudeSession("claude-sonnet-5-6", false, folder, instructions: said, key: paid));
            case ModelKind.ChatGpt:
                // CodexSession is not ported to Windows.
                throw new BrainError("ChatGPT sign-in is not available in Onyx for Windows. Choose Claude or another AI model.");
            default:
            {
                var url = Server();
                if (string.IsNullOrWhiteSpace(Model)) throw new BrainError(NoModel);
                var local = Kind == ModelKind.Local;
                var quick = new ServerSession(url, Model, key, local, apps, humour: humour);
                return new(() => quick, () => new ServerSession(url, Strong.Length == 0 ? Model : Strong, key, local, apps, humour: humour));
            }
        }
    }
}

/// <summary>Turns pieces of a reply into whole lines and leaves out think blocks, whose words could look like steps.</summary>
internal sealed class Reply
{
    private string text = "";
    private bool thinking;

    public List<string> Add(string more)
    {
        text += more;
        var output = new List<string>();
        int cut;
        while ((cut = text.IndexOf('\n')) >= 0)
        {
            if (Keep(text[..cut]) is { } line) output.Add(line);
            text = text[(cut + 1)..];
        }
        return output;
    }

    public List<string> End()
    {
        var left = text; text = "";
        return left.Length == 0 ? new() : Keep(left) is { } l ? new() { l } : new();
    }

    private string? Keep(string line)
    {
        var rest = line; var said = ""; var hid = false;
        while (true)
        {
            if (thinking)
            {
                hid = true;
                var end = rest.IndexOf("</think>", StringComparison.Ordinal);
                if (end < 0) break;
                thinking = false; rest = rest[(end + 8)..];
            }
            else if (rest.IndexOf("<think>", StringComparison.Ordinal) is var start and >= 0)
            {
                said += rest[..start]; thinking = true; rest = rest[(start + 7)..];
            }
            else if (rest.IndexOf("</think>", StringComparison.Ordinal) is var close and >= 0)
            {
                // Some models leave out the opening mark.
                hid = true; said = ""; rest = rest[(close + 8)..];
            }
            else { said += rest; break; }
        }
        return hid && Text.TrimSpaces(said).Length == 0 ? null : said;
    }
}
