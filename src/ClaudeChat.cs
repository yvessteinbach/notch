using System.Diagnostics;
using System.Text.Json;

namespace Notch;

/// <summary>Spricht mit der installierten Claude-CLI.</summary>
public sealed class ClaudeChat(Settings settings) : AgentChat("claude", "Claude")
{
    protected override string? SavedFolder { get => settings.ClaudeFolder; set { settings.ClaudeFolder = value; settings.Save(); } }
    protected override string? FindCli() => InPath("claude");
    protected override string Missing => T("Die Claude-CLI wurde nicht gefunden. Installiere Claude Code und versuche es nochmals.");

    // Freigaben laufen wie in der CLI eingestellt. Was nachfragen müsste, wird hier abgelehnt.
    protected override IEnumerable<string> Arguments() =>
        ((string[])["-p", "--input-format", "stream-json", "--output-format", "stream-json", "--include-partial-messages", "--verbose", "--append-system-prompt", Style])
        .Concat(SessionId != null ? ResumeArguments(SessionId) : []);
    protected override IEnumerable<string> ResumeArguments(string session) => ["--resume", session];

    protected override void Prepare(ProcessStartInfo info)
    {
        // Falls Notch selbst aus Claude Code gestartet wurde.
        info.Environment.Remove("CLAUDECODE");
        info.Environment.Remove("CLAUDE_CODE_ENTRYPOINT");
    }

    protected override Task SendCore(string text, bool started) => Write(new { type = "user", message = new { role = "user", content = new[] { new { type = "text", text } } } });
    protected override Task InterruptCore() => Write(new { type = "control_request", request_id = Guid.NewGuid().ToString(), request = new { subtype = "interrupt" } });

    /// <summary>Verarbeitet eine Zeile aus «--output-format stream-json».</summary>
    internal override void Handle(string line)
    {
        if (!line.StartsWith('{')) return;
        using var doc = JsonDocument.Parse(line);
        var j = doc.RootElement;
        // Text von Unteragenten gehört nicht in die Antwort.
        if (Str(j, "parent_tool_use_id") != null) return;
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
                    if (Str(block, "type") == "tool_use") Show(ToolText(Str(block, "name") ?? ""));
                    else if (Str(block, "type") == "thinking") Show(T("Denkt nach …"));
                    else if (Str(block, "type") == "text") Break();
                }
                else if (Str(ev, "type") == "content_block_delta" && ev.GetProperty("delta") is var d && Str(d, "type") == "text_delta") Append(Str(d, "text"));
                break;
            case "result":
                var error = j.TryGetProperty("is_error", out var isError) && isError.ValueKind == JsonValueKind.True;
                var result = Str(j, "result") ?? "";
                if (Stopping) { Stopped(); break; }
                if (error || Str(j, "subtype") is not (null or "success")) { Fail(result == "" ? T("{0} konnte nicht antworten.", Name) : result); break; }
                // Ohne Teilstücke (z. B. bei Slash-Befehlen) steht der Text nur im Ergebnis.
                if (!HasAnswer) Append(result);
                Done(j.TryGetProperty("permission_denials", out var denied) && denied.ValueKind == JsonValueKind.Array ? denied.EnumerateArray().Select(x => Str(x, "tool_name")).ToArray() : []);
                break;
        }
    }

    // ---------- Limits und Sessions ----------

    protected override async Task<Limits?> ReadLimits()
    {
        // Ohne Hooks und MCP-Server, damit die Abfrage nichts auslöst.
        var answer = await Ask(["-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose", "--no-session-persistence", "--strict-mcp-config", "--settings", """{"disableAllHooks":true}"""],
            [Control("initialize"), Control("get_usage")], j => Str(j, "type") == "control_response" && Str(j.GetProperty("response"), "request_id") == "get_usage");
        return answer is { } a ? ParseLimits(a) : null;

        static object Control(string what) => new { type = "control_request", request_id = what, request = new { subtype = what } };
    }

    internal static Limits? ParseLimits(JsonElement j)
    {
        if (!Has(j.GetProperty("response"), "response", out var r) || !Has(r, "rate_limits", out var all)) return null;
        return new(One("five_hour"), One("seven_day"));

        Limit? One(string name) => !Has(all, name, out var l) ? null : new(Number(l, "utilization") / 100, DateTimeOffset.TryParse(Str(l, "resets_at"), out var at) ? at : null);
    }

    /// <summary>Jede Claude-Session führt eine kleine Datei mit ihrem Zustand.</summary>
    protected override IEnumerable<AgentRun> ReadRuns()
    {
        var folder = new DirectoryInfo(Path.Combine(Home, ".claude", "sessions"));
        if (!folder.Exists) yield break;
        foreach (var file in folder.EnumerateFiles("*.json").OrderBy(f => f.Name))
        {
            AgentRun? run = null;
            try
            {
                using var s = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var doc = JsonDocument.Parse(s);
                if (Alive((int)Number(doc.RootElement, "pid"))) run = ParseRun(doc.RootElement);
            }
            // Wird gerade geschrieben oder ist eben verschwunden: beim nächsten Mal.
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
            if (run != null) yield return run;
        }

        static bool Alive(int pid)
        {
            // Auf Mac und Linux heisst der Prozess wie die Version, da zählt nur, ob es ihn gibt.
            try { using var p = System.Diagnostics.Process.GetProcessById(pid); return !OperatingSystem.IsWindows() || p.ProcessName.Contains("claude", StringComparison.OrdinalIgnoreCase) || p.ProcessName == "node"; }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
        }
    }

    internal static AgentRun? ParseRun(JsonElement j) => Str(j, "sessionId") is not { } id ? null : new(id, Str(j, "name") ?? Path.GetFileName(Str(j, "cwd") ?? ""), Str(j, "status") switch
    {
        "busy" => RunState.Busy,
        "waiting" or "blocked" or "needs_input" => RunState.Waiting,
        _ => RunState.Idle
    });

    static string ToolText(string tool) => tool switch
    {
        "Read" => T("Liest eine Datei …"),
        "Glob" or "Grep" or "ToolSearch" => T("Sucht …"),
        "WebSearch" or "WebFetch" => T("Sucht im Web …"),
        "Bash" or "PowerShell" => T("Führt einen Befehl aus …"),
        "Edit" or "Write" => T("Bearbeitet eine Datei …"),
        _ when tool.StartsWith("mcp__") && tool.Split("__") is [_, var server, ..] => T("Nutzt {0} …", server),
        _ => T("Nutzt {0} …", tool)
    };
}
