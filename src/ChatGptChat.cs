using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Notch;

/// <summary>Spricht über «codex app-server» mit ChatGPT, angemeldet mit dem Konto der Codex-CLI.</summary>
public sealed class ChatGptChat(Settings settings) : AgentChat("chatgpt", "ChatGPT")
{
    const int Initialize = 1, OpenThread = 2, StartTurn = 3, Interrupt = 4;
    readonly List<string> _denied = [];
    string? _pending, _turn;

    protected override string? SavedFolder { get => settings.ChatGptFolder; set { settings.ChatGptFolder = value; settings.Save(); } }
    protected override string? FindCli() => InPath("codex");
    protected override string Missing => T("Die Codex-CLI wurde nicht gefunden. Installiere sie, melde dich mit «codex login» an und versuche es nochmals.");
    protected override IEnumerable<string> Arguments() => ["app-server"];
    protected override IEnumerable<string> ResumeArguments(string session) => ["resume", session];

    static readonly object Hello = new { id = Initialize, method = "initialize", @params = new { clientInfo = new { name = "notch", title = "Notch", version = "1.0" } } };

    protected override Task SendCore(string text, bool started)
    {
        _denied.Clear();
        _turn = null;
        if (!started && SessionId != null) return Turn(text);
        // Erst nach Begrüssung und Eröffnung des Gesprächs geht die Nachricht hinaus.
        _pending = text;
        return started ? Write(Hello) : Open();
    }

    Task Open()
    {
        var p = new Dictionary<string, object> { ["cwd"] = Folder, ["developerInstructions"] = Style };
        // Codex dürfte im Arbeitsordner sonst ungefragt schreiben. Im ganzen Benutzerordner soll es nur lesen.
        if (Folder == Home) p["sandbox"] = "read-only";
        if (SessionId != null) { p["threadId"] = SessionId; p["excludeTurns"] = true; }
        return Write(new { id = OpenThread, method = SessionId != null ? "thread/resume" : "thread/start", @params = p });
    }

    Task Turn(string text) => Write(new { id = StartTurn, method = "turn/start", @params = new { threadId = SessionId, input = new[] { new { type = "text", text, text_elements = Array.Empty<object>() } } } });

    protected override Task InterruptCore() => _turn == null ? Task.CompletedTask : Write(new { id = Interrupt, method = "turn/interrupt", @params = new { threadId = SessionId, turnId = _turn } });

    internal override void Handle(string line)
    {
        if (!line.StartsWith('{')) return;
        using var doc = JsonDocument.Parse(line);
        var j = doc.RootElement;
        var method = Str(j, "method");
        var p = j.TryGetProperty("params", out var ps) ? ps : default;
        if (method == null) Answered(j);
        else if (j.TryGetProperty("id", out var id)) Asked(id.Clone(), method, p);
        // Unteragenten haben ein eigenes Gespräch und gehören nicht in die Antwort.
        else if (Str(p, "threadId") is { } thread && thread != SessionId) return;
        else Notified(method, p);
    }

    void Answered(JsonElement j)
    {
        if (!j.TryGetProperty("id", out var n) || n.ValueKind != JsonValueKind.Number) return;
        var id = n.GetInt32();
        if (j.TryGetProperty("error", out var error))
        {
            if (id == Interrupt || !Busy) return;
            // Ein Gespräch, das sich nicht fortsetzen lässt, soll das nächste nicht blockieren.
            if (id == OpenThread) SessionId = null;
            Fail(Str(error, "message") ?? T("{0} konnte nicht antworten.", Name));
            return;
        }
        var result = j.GetProperty("result");
        switch (id)
        {
            case Initialize:
                Forget(Greet());
                break;
            case OpenThread:
                SessionId = Str(result.GetProperty("thread"), "id");
                if (_pending is not { } text) break;
                _pending = null;
                if (Stopping) Stopped(); else Forget(Turn(text));
                break;
            case StartTurn:
                _turn = Str(result.GetProperty("turn"), "id");
                if (Stopping) Forget(InterruptCore());
                break;
        }

        async Task Greet() { await Write(new { method = "initialized" }); await Open(); }
    }

    /// <summary>Codex fragt nach einer Freigabe. Im Popup gibt es keine Nachfragen, also lautet die Antwort Nein.</summary>
    void Asked(JsonElement id, string method, JsonElement p)
    {
        (string? What, object? Result) no = method switch
        {
            "item/commandExecution/requestApproval" => (T("Befehl"), new { decision = "decline" }),
            "item/fileChange/requestApproval" => (T("Datei ändern"), new { decision = "decline" }),
            "item/permissions/requestApproval" => (T("Zugriff"), new { permissions = new { }, scope = "turn" }),
            "mcpServer/elicitation/request" => (Str(p, "serverName") ?? T("Werkzeug"), new { action = "decline", content = (object?)null, _meta = (object?)null }),
            _ => (null, null)
        };
        if (no.What != null) _denied.Add(no.What);
        Forget(no.Result != null ? Write(new { id, result = no.Result }) : Write(new { id, error = new { code = -32601, message = "Not supported by Notch" } }));
    }

    void Notified(string method, JsonElement p)
    {
        switch (method)
        {
            case "item/started":
                var item = p.GetProperty("item");
                switch (Str(item, "type"))
                {
                    case "agentMessage": Break(); break;
                    case "reasoning": Show(T("Denkt nach …")); break;
                    case "commandExecution": Show(T("Führt einen Befehl aus …")); break;
                    case "fileChange": Show(T("Bearbeitet eine Datei …")); break;
                    case "webSearch": Show(T("Sucht im Web …")); break;
                    case "imageGeneration": Show(T("Zeichnet ein Bild …")); break;
                    case "mcpToolCall": Show(T("Nutzt {0} …", Str(item, "server"))); break;
                }
                break;
            case "item/agentMessage/delta":
                Append(Str(p, "delta"));
                break;
            case "turn/completed":
                var turn = p.GetProperty("turn");
                if (Stopping || Str(turn, "status") == "interrupted") Stopped();
                else if (Str(turn, "status") == "failed") Fail((turn.TryGetProperty("error", out var e) ? Str(e, "message") : null) ?? T("{0} konnte nicht antworten.", Name));
                else Done(_denied);
                break;
        }
    }

    // ---------- Limits und Sessions ----------

    protected override async Task<Limits?> ReadLimits()
    {
        var answer = await Ask(["app-server"], [Hello, new { method = "initialized" }, new { id = 2, method = "account/rateLimits/read" }],
            j => j.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number && id.GetInt32() == 2);
        return answer is { } a ? ParseLimits(a) : null;
    }

    internal static Limits? ParseLimits(JsonElement j)
    {
        if (!Has(j, "result", out var r) || !Has(r, "rateLimits", out var all)) return null;
        Limit? session = null, week = null;
        // Je nach Abo fehlt eines der Fenster, darum zählt die Dauer und nicht die Reihenfolge.
        foreach (var name in new[] { "primary", "secondary" })
        {
            if (!Has(all, name, out var l)) continue;
            var limit = new Limit(Number(l, "usedPercent") / 100, Number(l, "resetsAt") is > 0 and var at ? DateTimeOffset.FromUnixTimeSeconds((long)at) : null);
            if (Number(l, "windowDurationMins") > 24 * 60) week = limit; else session = limit;
        }
        return new(session, week);
    }

    readonly Dictionary<string, (DateTime Written, AgentRun? Run)> _logs = [];

    /// <summary>Codex kennt keinen Zustand von aussen. Ob gearbeitet wird, steht am Ende des Protokolls jeder Sitzung.</summary>
    protected override IEnumerable<AgentRun> ReadRuns()
    {
        var root = Path.Combine(Home, ".codex", "sessions");
        for (var day = 0; day < 7; day++)
        {
            var folder = new DirectoryInfo(Path.Combine([root, .. DateTime.Now.AddDays(-day).ToString("yyyy-MM-dd").Split('-')]));
            if (!folder.Exists) continue;
            foreach (var file in folder.EnumerateFiles("rollout-*.jsonl"))
            {
                // Ohne Lebenszeichen seit einer Viertelstunde läuft da nichts mehr.
                if (DateTime.UtcNow - file.LastWriteTimeUtc > TimeSpan.FromMinutes(15)) { _logs.Remove(file.FullName); continue; }
                if (!_logs.TryGetValue(file.FullName, out var known) || known.Written != file.LastWriteTimeUtc)
                {
                    try { known = (file.LastWriteTimeUtc, ReadLog(file.FullName)); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
                    _logs[file.FullName] = known;
                }
                if (known.Run != null) yield return known.Run;
            }
        }
    }

    static AgentRun? ReadLog(string path)
    {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var head = Part(0, 4096);
        for (var size = 128 * 1024; ; size *= 8)
        {
            var from = Math.Max(0, s.Length - size);
            if (ParseLog(Path.GetFileNameWithoutExtension(path)[^36..], head, Part(from, size)) is var (run, found) && (found || from == 0 || size > 8_000_000)) return run;
        }

        string Part(long from, int size)
        {
            s.Position = from;
            var buffer = new byte[Math.Min(size, s.Length - from)];
            return Encoding.UTF8.GetString(buffer, 0, s.ReadAtLeast(buffer, buffer.Length, false));
        }
    }

    /// <summary>Gespräche aus der Notch selbst und Unteragenten zählen nicht.</summary>
    internal static (AgentRun? Run, bool Found) ParseLog(string id, string head, string tail)
    {
        if (head.Contains("\"originator\":\"notch\"") || head.Contains("\"subagent\"")) return (null, true);
        int start = Last("task_started"), end = Math.Max(Last("task_complete"), Last("turn_aborted"));
        var cwd = Regex.Match(head, "\"cwd\":\"(.*?)\"").Groups[1].Value.Replace("\\\\", "\\");
        return (new(id, cwd.Split('/', '\\').LastOrDefault(x => x != "") ?? cwd, start > end ? RunState.Busy : RunState.Idle), start >= 0 || end >= 0);

        int Last(string type) => tail.LastIndexOf($"\"type\":\"event_msg\",\"payload\":{{\"type\":\"{type}\"", StringComparison.Ordinal);
    }

    static async void Forget(Task task)
    {
        try { await task; }
        catch (Exception e) when (e is IOException or InvalidOperationException) { Log.Write("ChatGPT senden", e); }
    }
}
