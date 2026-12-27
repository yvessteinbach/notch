using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Notch;

/// <summary>Talks to ChatGPT through <c>codex app-server</c>, signed in with the account of the Codex CLI.</summary>
public sealed class ChatGptChat(Settings settings) : AgentChat("chatgpt", "ChatGPT")
{
    const int Initialize = 1,
        OpenThread = 2,
        StartTurn = 3,
        Interrupt = 4;
    readonly List<string> _denied = [];
    string? _pending,
        _turn;

    protected override string? SavedFolder
    {
        get => settings.ChatGptFolder;
        set
        {
            settings.ChatGptFolder = value;
            settings.Save();
        }
    }

    protected override string? FindCli() => InPath("codex");

    protected override string Missing => T("The Codex CLI was not found. Install it, sign in with “codex login” and try again.");

    protected override IEnumerable<string> Arguments() => ["app-server"];

    protected override IEnumerable<string> ResumeArguments(string session) => ["resume", session];

    static readonly object Hello = new
    {
        id = Initialize,
        method = "initialize",
        @params = new
        {
            clientInfo = new
            {
                name = "notch",
                title = "Notch",
                version = "1.0",
            },
        },
    };

    protected override Task SendCore(string text, bool started)
    {
        _denied.Clear();
        _turn = null;
        if (!started && SessionId != null)
            return Turn(text);
        // The message goes out only after the handshake and once the thread is open.
        _pending = text;
        return started ? Write(Hello) : Open();
    }

    Task Open()
    {
        var p = new Dictionary<string, object> { ["cwd"] = Folder, ["developerInstructions"] = Style };
        // In a project folder Codex may write without asking. In the whole user folder it should only read.
        if (Folder == Home)
            p["sandbox"] = "read-only";
        if (SessionId != null)
        {
            p["threadId"] = SessionId;
            p["excludeTurns"] = true;
        }
        return Write(
            new
            {
                id = OpenThread,
                method = SessionId != null ? "thread/resume" : "thread/start",
                @params = p,
            }
        );
    }

    Task Turn(string text) =>
        Write(
            new
            {
                id = StartTurn,
                method = "turn/start",
                @params = new
                {
                    threadId = SessionId,
                    input = new[]
                    {
                        new
                        {
                            type = "text",
                            text,
                            text_elements = Array.Empty<object>(),
                        },
                    },
                },
            }
        );

    protected override Task InterruptCore() =>
        _turn == null
            ? Task.CompletedTask
            : Write(
                new
                {
                    id = Interrupt,
                    method = "turn/interrupt",
                    @params = new { threadId = SessionId, turnId = _turn },
                }
            );

    internal override void Handle(string line)
    {
        if (!line.StartsWith('{'))
            return;
        using var doc = JsonDocument.Parse(line);
        var j = doc.RootElement;
        var method = Str(j, "method");
        var p = j.TryGetProperty("params", out var ps) ? ps : default;
        if (method == null)
            Answered(j);
        else if (j.TryGetProperty("id", out var id))
            Asked(id.Clone(), method, p);
        // Subagents have a thread of their own and do not belong in the reply.
        else if (Str(p, "threadId") is { } thread && thread != SessionId)
            return;
        else
            Notified(method, p);
    }

    void Answered(JsonElement j)
    {
        if (!j.TryGetProperty("id", out var n) || n.ValueKind != JsonValueKind.Number)
            return;
        var id = n.GetInt32();
        if (j.TryGetProperty("error", out var error))
        {
            if (id == Interrupt || !Busy)
                return;
            // A conversation that cannot be resumed must not block the next one.
            if (id == OpenThread)
                SessionId = null;
            Fail(Str(error, "message") ?? T("{0} could not reply.", Name));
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
                if (_pending is not { } text)
                    break;
                _pending = null;
                if (Stopping)
                    Stopped();
                else
                    Forget(Turn(text));
                break;
            case StartTurn:
                _turn = Str(result.GetProperty("turn"), "id");
                if (Stopping)
                    Forget(InterruptCore());
                break;
        }

        async Task Greet()
        {
            await Write(new { method = "initialized" });
            await Open();
        }
    }

    /// <summary>Codex asks for approval. The popup never prompts, so the answer is no.</summary>
    void Asked(JsonElement id, string method, JsonElement p)
    {
        (string? What, object? Result) no = method switch
        {
            "item/commandExecution/requestApproval" => (T("Command"), new { decision = "decline" }),
            "item/fileChange/requestApproval" => (T("Change file"), new { decision = "decline" }),
            "item/permissions/requestApproval" => (T("Access"), new { permissions = new { }, scope = "turn" }),
            "mcpServer/elicitation/request" => (
                Str(p, "serverName") ?? T("Tool"),
                new
                {
                    action = "decline",
                    content = (object?)null,
                    _meta = (object?)null,
                }
            ),
            _ => (null, null),
        };
        if (no.What != null)
            _denied.Add(no.What);
        Forget(
            no.Result != null
                ? Write(new { id, result = no.Result })
                : Write(new { id, error = new { code = -32601, message = "Not supported by Notch" } })
        );
    }

    void Notified(string method, JsonElement p)
    {
        switch (method)
        {
            case "item/started":
                var item = p.GetProperty("item");
                switch (Str(item, "type"))
                {
                    case "agentMessage":
                        Break();
                        break;
                    case "reasoning":
                        Show(T("Thinking …"));
                        break;
                    case "commandExecution":
                        Show(T("Running a command …"));
                        break;
                    case "fileChange":
                        Show(T("Editing a file …"));
                        break;
                    case "webSearch":
                        Show(T("Searching the web …"));
                        break;
                    case "imageGeneration":
                        Show(T("Drawing an image …"));
                        break;
                    case "mcpToolCall":
                        Show(T("Using {0} …", Str(item, "server")));
                        break;
                }
                break;
            case "item/agentMessage/delta":
                Append(Str(p, "delta"));
                break;
            case "turn/completed":
                var turn = p.GetProperty("turn");
                if (Stopping || Str(turn, "status") == "interrupted")
                    Stopped();
                else if (Str(turn, "status") == "failed")
                    Fail((turn.TryGetProperty("error", out var e) ? Str(e, "message") : null) ?? T("{0} could not reply.", Name));
                else
                    Done(_denied);
                break;
        }
    }

    // ---------- Limits and sessions ----------

    protected override async Task<Limits?> ReadLimits()
    {
        var answer = await Ask(
            ["app-server"],
            [Hello, new { method = "initialized" }, new { id = 2, method = "account/rateLimits/read" }],
            j => j.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number && id.GetInt32() == 2
        );
        return answer is { } a ? ParseLimits(a) : null;
    }

    internal static Limits? ParseLimits(JsonElement j)
    {
        if (!Has(j, "result", out var r) || !Has(r, "rateLimits", out var all))
            return null;
        Limit? session = null,
            week = null;
        // Depending on the plan one of the windows is missing, so go by duration and not by order.
        foreach (var name in new[] { "primary", "secondary" })
        {
            if (!Has(all, name, out var l))
                continue;
            var limit = new Limit(
                Number(l, "usedPercent") / 100,
                Number(l, "resetsAt") is > 0 and var at ? DateTimeOffset.FromUnixTimeSeconds((long)at) : null
            );
            if (Number(l, "windowDurationMins") > 24 * 60)
                week = limit;
            else
                session = limit;
        }
        return new(session, week);
    }

    readonly Dictionary<string, (DateTime Written, AgentRun? Run)> _logs = [];

    /// <summary>Codex does not expose its state. Whether it is working can be read from the end of each session log.</summary>
    protected override IEnumerable<AgentRun> ReadRuns()
    {
        var root = Path.Combine(Home, ".codex", "sessions");
        for (var day = 0; day < 7; day++)
        {
            var folder = new DirectoryInfo(Path.Combine([root, .. DateTime.Now.AddDays(-day).ToString("yyyy-MM-dd").Split('-')]));
            if (!folder.Exists)
                continue;
            foreach (var file in folder.EnumerateFiles("rollout-*.jsonl"))
            {
                // No sign of life for a quarter of an hour means nothing is running there.
                if (DateTime.UtcNow - file.LastWriteTimeUtc > TimeSpan.FromMinutes(15))
                {
                    _logs.Remove(file.FullName);
                    continue;
                }
                if (!_logs.TryGetValue(file.FullName, out var known) || known.Written != file.LastWriteTimeUtc)
                {
                    try
                    {
                        known = (file.LastWriteTimeUtc, ReadLog(file.FullName));
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        continue;
                    }
                    _logs[file.FullName] = known;
                }
                if (known.Run != null)
                    yield return known.Run;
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
            if (
                ParseLog(Path.GetFileNameWithoutExtension(path)[^36..], head, Part(from, size)) is var (run, found)
                && (found || from == 0 || size > 8_000_000)
            )
                return run;
        }

        string Part(long from, int size)
        {
            s.Position = from;
            var buffer = new byte[Math.Min(size, s.Length - from)];
            return Encoding.UTF8.GetString(buffer, 0, s.ReadAtLeast(buffer, buffer.Length, false));
        }
    }

    /// <summary>Conversations from Notch itself and subagents do not count.</summary>
    internal static (AgentRun? Run, bool Found) ParseLog(string id, string head, string tail)
    {
        if (head.Contains("\"originator\":\"notch\"") || head.Contains("\"subagent\""))
            return (null, true);
        int start = Last("task_started"),
            end = Math.Max(Last("task_complete"), Last("turn_aborted"));
        var cwd = Regex.Match(head, "\"cwd\":\"(.*?)\"").Groups[1].Value.Replace("\\\\", "\\");
        return (
            new(id, cwd.Split('/', '\\').LastOrDefault(x => x != "") ?? cwd, start > end ? RunState.Busy : RunState.Idle),
            start >= 0 || end >= 0
        );

        int Last(string type) => tail.LastIndexOf($"\"type\":\"event_msg\",\"payload\":{{\"type\":\"{type}\"", StringComparison.Ordinal);
    }

    static async void Forget(Task task)
    {
        try
        {
            await task;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            Log.Write("ChatGPT: sending", e);
        }
    }
}
