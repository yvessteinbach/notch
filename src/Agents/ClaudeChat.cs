using System.Diagnostics;
using System.Text.Json;

namespace Notch;

/// <summary>Talks to the installed Claude CLI.</summary>
public sealed class ClaudeChat(Settings settings) : AgentChat("claude", "Claude")
{
    protected override string? SavedFolder
    {
        get => settings.ClaudeFolder;
        set
        {
            settings.ClaudeFolder = value;
            settings.Save();
        }
    }

    protected override string? FindCli() => InPath("claude");

    public override string Missing => T("The Claude CLI was not found. Install Claude Code and try again.");

    // Permissions follow the CLI settings. Whatever would need a prompt is declined here.
    protected override IEnumerable<string> Arguments() =>
        (
            (string[])
                [
                    "-p",
                    "--input-format",
                    "stream-json",
                    "--output-format",
                    "stream-json",
                    "--include-partial-messages",
                    "--verbose",
                    "--append-system-prompt",
                    Style,
                ]
        ).Concat(SessionId != null ? ResumeArguments(SessionId) : []);

    protected override IEnumerable<string> ResumeArguments(string session) => ["--resume", session];

    protected override void Prepare(ProcessStartInfo info)
    {
        // In case Notch itself was started from Claude Code.
        info.Environment.Remove("CLAUDECODE");
        info.Environment.Remove("CLAUDE_CODE_ENTRYPOINT");
    }

    protected override Task SendCore(string text, bool started) =>
        Write(new { type = "user", message = new { role = "user", content = new[] { new { type = "text", text } } } });

    protected override Task InterruptCore() =>
        Write(
            new
            {
                type = "control_request",
                request_id = Guid.NewGuid().ToString(),
                request = new { subtype = "interrupt" },
            }
        );

    /// <summary>Handles one line of <c>--output-format stream-json</c>.</summary>
    internal override void Handle(string line)
    {
        if (!line.StartsWith('{'))
            return;
        using var doc = JsonDocument.Parse(line);
        var j = doc.RootElement;
        // Text from subagents does not belong in the reply.
        if (Str(j, "parent_tool_use_id") != null)
            return;
        switch (Str(j, "type"))
        {
            case "system" when Str(j, "subtype") == "init":
                SessionId = Str(j, "session_id");
                break;
            case "stream_event":
                var ev = j.GetProperty("event");
                if (Str(ev, "type") == "content_block_start")
                {
                    var block = ev.GetProperty("content_block");
                    if (Str(block, "type") == "tool_use")
                        Show(ToolText(Str(block, "name") ?? ""));
                    else if (Str(block, "type") == "thinking")
                        Show(T("Thinking …"));
                    else if (Str(block, "type") == "text")
                        Break();
                }
                else if (Str(ev, "type") == "content_block_delta" && ev.GetProperty("delta") is var d && Str(d, "type") == "text_delta")
                    Append(Str(d, "text"));
                break;
            case "result":
                var error = j.TryGetProperty("is_error", out var isError) && isError.ValueKind == JsonValueKind.True;
                var result = Str(j, "result") ?? "";
                if (Stopping)
                {
                    Stopped();
                    break;
                }
                if (error || Str(j, "subtype") is not (null or "success"))
                {
                    Fail(result == "" ? T("{0} could not reply.", Name) : result);
                    break;
                }
                // Without partial messages (slash commands, for example) the text is only in the result.
                if (!HasAnswer)
                    Append(result);
                Done(
                    j.TryGetProperty("permission_denials", out var denied) && denied.ValueKind == JsonValueKind.Array
                        ? denied.EnumerateArray().Select(x => Str(x, "tool_name")).ToArray()
                        : []
                );
                break;
        }
    }

    // ---------- Limits and sessions ----------

    protected override async Task<Limits?> ReadLimits()
    {
        // Without hooks and MCP servers, so the query has no side effects.
        var answer = await Ask(
            [
                "-p",
                "--input-format",
                "stream-json",
                "--output-format",
                "stream-json",
                "--verbose",
                "--no-session-persistence",
                "--strict-mcp-config",
                "--settings",
                """{"disableAllHooks":true}""",
            ],
            [Control("initialize"), Control("get_usage")],
            j => ReplyTo(j, "get_usage"),
            j => ReplyTo(j, "initialize")
        );
        return answer is { } a ? ParseLimits(a) : null;

        static bool ReplyTo(JsonElement j, string id) =>
            Str(j, "type") == "control_response" && Has(j, "response", out var response) && Str(response, "request_id") == id;

        static object Control(string what) =>
            new
            {
                type = "control_request",
                request_id = what,
                request = new { subtype = what },
            };
    }

    internal static Limits? ParseLimits(JsonElement j)
    {
        if (!Has(j, "response", out var envelope) || !Has(envelope, "response", out var r))
            return null;
        // Some CLI responses contain only one window. Missing usage is different from zero usage.
        var all = Has(r, "rate_limits", out var limits) ? limits : r;
        var session = One("five_hour");
        var week = One("seven_day");
        return session == null && week == null ? null : new(session, week);

        Limit? One(string name)
        {
            if (!Has(all, name, out var window))
                return null;
            if (!window.TryGetProperty("utilization_precise", out var value) || value.ValueKind != JsonValueKind.Number)
                if (!window.TryGetProperty("utilization", out value) || value.ValueKind != JsonValueKind.Number)
                    return null;
            return new(value.GetDouble() / 100, DateTimeOffset.TryParse(Str(window, "resets_at"), out var at) ? at : null);
        }
    }

    /// <summary>Every Claude session keeps a small file with its state.</summary>
    protected override IEnumerable<AgentRun> ReadRuns()
    {
        var folder = new DirectoryInfo(Path.Combine(Home, ".claude", "sessions"));
        if (!folder.Exists)
            yield break;
        foreach (var file in folder.EnumerateFiles("*.json").OrderBy(f => f.Name))
        {
            AgentRun? run = null;
            try
            {
                using var s = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var doc = JsonDocument.Parse(s);
                if (Alive((int)Number(doc.RootElement, "pid")))
                    run = ParseRun(doc.RootElement);
            }
            // Being written right now, or just gone: try again next time.
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
            if (run != null)
                yield return run;
        }

        static bool Alive(int pid)
        {
            // On macOS and Linux the process is named after its version, so only its existence counts.
            try
            {
                using var p = System.Diagnostics.Process.GetProcessById(pid);
                return !OperatingSystem.IsWindows()
                    || p.ProcessName.Contains("claude", StringComparison.OrdinalIgnoreCase)
                    || p.ProcessName == "node";
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException)
            {
                return false;
            }
        }
    }

    internal static AgentRun? ParseRun(JsonElement j) =>
        Str(j, "sessionId") is not { } id
            ? null
            : new(
                id,
                Str(j, "name") ?? Path.GetFileName(Str(j, "cwd") ?? ""),
                Str(j, "status") switch
                {
                    "busy" => RunState.Busy,
                    "waiting" or "blocked" or "needs_input" => RunState.Waiting,
                    _ => RunState.Idle,
                }
            );

    static string ToolText(string tool) =>
        tool switch
        {
            "Read" => T("Reading a file …"),
            "Glob" or "Grep" or "ToolSearch" => T("Searching …"),
            "WebSearch" or "WebFetch" => T("Searching the web …"),
            "Bash" or "PowerShell" => T("Running a command …"),
            "Edit" or "Write" => T("Editing a file …"),
            _ when tool.StartsWith("mcp__") && tool.Split("__") is [_, var server, ..] => T("Using {0} …", server),
            _ => T("Using {0} …", tool),
        };
}
