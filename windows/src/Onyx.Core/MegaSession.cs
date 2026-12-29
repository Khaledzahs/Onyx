using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace Onyx.Core;

public enum MegaDid { Search, Page, Read, Wrote, Refused, Done }

/// <summary>Something that Mega did. <paramref name="What"/>: the name of the site or file, why it was refused, or for <see cref="MegaDid.Done"/> its report.</summary>
public sealed record MegaNews(MegaDid Did, string What);

/// <summary>Swap this to use another worker.</summary>
public interface IMega
{
    /// <summary>Works on one task to its end; the last news is <see cref="MegaDid.Done"/>. Cancelling ends it at once. Throws a <see cref="BrainError"/> that the owner should hear about.</summary>
    /// <param name="before">What it should know. Its own old reports are in there, so no address in it may be opened.</param>
    /// <param name="said">The owner's words.</param>
    IAsyncEnumerable<MegaNews> Work(string before, string said, CancellationToken token);
    /// <summary>More words of the owner while it works.</summary>
    void Add(string words);
}

/// <summary>
/// One <c>claude.exe</c> for each task, on the owner's own login or API key. It has six tools, no shell, no MCP servers and no settings, and
/// Claude Code itself keeps the file tools in <paramref name="folder"/>. Before each use of a tool it asks here (<see cref="MegaGate"/>).
/// It keeps nothing: what was done before comes with the task.
/// </summary>
/// <param name="folder">The one folder that it works in.</param>
/// <param name="prompts">Where the file with its instructions goes.</param>
/// <param name="start">Starts its program so that it ends with Onyx, also after a crash.</param>
public sealed class MegaSession(string folder, string prompts, string system, string? key = null, string? executable = null, string model = Mega.Model, Func<ProcessStartInfo, Process>? start = null) : IMega
{
    /// <summary>No byte for this long: it hangs. A long search or a long thought sends something more often.</summary>
    private const int SilentMs = 300_000, LongestMs = 3_600_000;
    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// --restricted: no shell, and file tools only in the working folder. --tools: nothing but these. "ask" with --permission-prompt-tool: each
    /// use waits for <see cref="Judge"/>, and without an answer it does not happen. The rest: no MCP server, setting, skill or record of the owner's Claude Code.
    /// </summary>
    internal static string[] Arguments(string model, string prompt) => new[] { "-p", "--restricted", "--model", model, "--input-format", "stream-json", "--output-format", "stream-json", "--verbose",
        "--include-partial-messages", "--tools", "Read,Glob,Write,Edit,WebSearch,WebFetch", "--strict-mcp-config", "--setting-sources", "", "--disable-slash-commands", "--no-session-persistence",
        "--permission-prompt-tool", "stdio", "--settings", """{"permissions":{"ask":["Read","Glob","Grep","Write","Edit","WebFetch","WebSearch"],"defaultMode":"default"}}""",
        "--system-prompt-file", prompt, "--effort", "high" };

    private readonly object gate = new();
    private readonly MegaGate wall = new(folder);
    /// <summary>Which tool a result belongs to, and the files that this task made or has a copy of.</summary>
    private readonly Dictionary<string, (string Tool, string Prompt)> uses = new();
    private readonly HashSet<string> saved = new(StringComparer.OrdinalIgnoreCase);
    private StreamWriter? input;
    /// <summary>Words were added that it has not read yet, so the next end is not the last one.</summary>
    private bool owed;

    public void Add(string words)
    {
        lock (gate)
        {
            if (input is null) return;
            wall.Learn(words);
            owed = true;
            Tell(words);
        }
    }

    private void Tell(string words) => Send(new JsonObject { ["type"] = "user", ["message"] = new JsonObject { ["role"] = "user", ["content"] = Outgoing.Clean(words, key) } });
    private void Send(JsonObject line) { input!.Write(line.ToJsonString(Plain) + "\n"); input.Flush(); }

    public async IAsyncEnumerable<MegaNews> Work(string before, string said, [EnumeratorCancellation] CancellationToken token)
    {
        var path = executable ?? ClaudeSession.Executable() ?? throw new BrainError("Claude Code is not installed, and Mega runs on it.");
        Directory.CreateDirectory(folder);
        var told = Outgoing.Clean(system, key);
        var file = ClaudeSession.PromptFile(prompts, Environment.ProcessId, told);
        var info = ClaudeSession.Launch(path, folder, key, Arguments(model, file));
        // The notes of Claude Code in this folder and above it are not for Mega.
        info.Environment["CLAUDE_CODE_DISABLE_CLAUDE_MDS"] = "1";
        var tail = new Tail();
        Process p;
        try { ClaudeSession.WritePrompt(file, told); p = start is null ? Process.Start(info)! : start(info); }
        catch (Exception e) { throw new BrainError("Mega could not start: " + Text.Prefix(e.Message, 120)); }
        using var its = p;
        p.ErrorDataReceived += (_, e) => { if (e.Data is { } line) tail.Add(line); };
        try
        {
            p.BeginErrorReadLine();
            lock (gate) { input = p.StandardInput; wall.Learn(said); Tell(before + said); }
            var clock = Stopwatch.StartNew();
            while (true)
            {
                using var quiet = CancellationTokenSource.CreateLinkedTokenSource(token);
                quiet.CancelAfter((int)Math.Min(SilentMs, Math.Max(1, LongestMs - clock.ElapsedMilliseconds)));
                string? line;
                try { line = await p.StandardOutput.ReadLineAsync(quiet.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                { throw new BrainError(clock.ElapsedMilliseconds >= LongestMs ? "Mega worked for an hour without an end, so I stopped it." : "Mega gave no sign of life for five minutes, so I stopped it."); }
                if (line is null) throw new BrainError(tail.Format(p.WaitForExit(2000) ? p.ExitCode : null));
                if (Read(line) is not { } news) continue;
                yield return news;
                if (news.Did == MegaDid.Done) yield break;
            }
        }
        finally
        {
            lock (gate) input = null;
            try { if (!p.HasExited) p.Kill(true); } catch (Exception) { }
        }
    }

    /// <summary>One line of claude.exe. Its questions are answered here.</summary>
    private MegaNews? Read(string line)
    {
        JsonObject? o;
        try { o = JsonNode.Parse(line) as JsonObject; } catch (JsonException) { return null; }
        switch ((string?)o?["type"])
        {
            case "control_request" when o["request"] is JsonObject r && (string?)r["subtype"] == "can_use_tool": return Asked((string?)o["request_id"] ?? "", (string?)r["tool_name"] ?? "", r["input"] as JsonObject ?? new());
            case "stream_event" when ((string?)o["event"]?["type"]) == "message_start": lock (gate) owed = false; return null;
            case "assistant":
                foreach (var part in o["message"]?["content"] as JsonArray ?? new()) if ((string?)part?["type"] == "tool_use") uses[(string?)part["id"] ?? ""] = ((string?)part["name"] ?? "", part["input"]?["prompt"] is JsonValue v && v.TryGetValue<string>(out var prompt) ? prompt : "");
                return null;
            case "user" when (o["message"]?["content"]) is JsonArray parts:
                // Not what stands in its own files: it could have written an address there itself.
                foreach (var part in parts) if ((string?)part?["type"] == "tool_result" && uses.TryGetValue((string?)part["tool_use_id"] ?? "", out var use)) wall.Learn(use.Tool, use.Prompt, o["tool_use_result"] as JsonObject);
                return null;
            case "result":
                lock (gate) if (owed) return null;
                var said = (string?)o["result"] ?? "";
                if (o["is_error"] is JsonValue bad && bad.TryGetValue<bool>(out var wrong) && wrong || said.Length == 0) throw new BrainError("Mega had to stop: " + (said.Length > 0 ? Text.Prefix(said, 160) : "it gave no report."));
                return new(MegaDid.Done, said);
            default: return null;
        }
    }

    private MegaNews Asked(string id, string tool, JsonObject wish)
    {
        var why = wall.Judge(tool, wish);
        var input = (JsonObject)wish.DeepClone();
        var at = "";
        if (why is null && tool is "Read" or "Write" or "Edit")
        {
            // The path that was judged, and not another way to write it.
            input["file_path"] = at = wall.Place((string?)wish["file_path"] ?? "")!;
            if (tool != "Read" && !Keep(at)) why = "The version before could not be saved, so this file stays as it is. Write a new one.";
        }
        if (why is null && tool == "WebFetch") input["url"] = wall.Shown((string?)wish["url"] ?? "");
        var answer = why is null ? new JsonObject { ["behavior"] = "allow", ["updatedInput"] = input } : new JsonObject { ["behavior"] = "deny", ["message"] = why };
        lock (gate) if (this.input is not null) Send(new JsonObject { ["type"] = "control_response", ["response"] = new JsonObject { ["subtype"] = "success", ["request_id"] = id, ["response"] = answer } });
        if (why is not null) return new(MegaDid.Refused, tool + ": " + why);
        return tool switch
        {
            "WebSearch" => new(MegaDid.Search, (string?)wish["query"] ?? ""),
            "WebFetch" => new(MegaDid.Page, Uri.TryCreate((string?)wish["url"], UriKind.Absolute, out var u) ? u.Host : ""),
            "Write" or "Edit" => new(MegaDid.Wrote, Path.GetRelativePath(folder, at)),
            _ => new(MegaDid.Read, at.Length > 0 ? Path.GetFileName(at) : ""),
        };
    }

    /// <summary>A file that was there before this task is copied aside once, so nothing of it is lost.</summary>
    private bool Keep(string file)
    {
        if (!saved.Add(file) || !File.Exists(file)) return true;
        try
        {
            var aside = Directory.CreateDirectory(Path.Combine(folder, MegaGate.Earlier));
            File.Copy(file, Path.Combine(aside.FullName, $"{Path.GetFileNameWithoutExtension(file)} {DateTime.Now:yyyy-MM-dd HHmmss}{Path.GetExtension(file)}"), true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { saved.Remove(file); return false; }
    }
}
