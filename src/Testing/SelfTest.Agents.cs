namespace Notch;

/// <summary>Limits, status and conversations of Claude and ChatGPT.</summary>
internal sealed partial class SelfTest
{
    Task AgentLimits()
    {
        SampleLimits();
        // Limits and status
        _window.SetWidget(0, "claude");
        _window.SetWidget(1, "chatgpt");
        _window.Open(Page.Home);
        Shot("23-limits");
        _window.Chats[0].Limits = null;
        _window.Chats[0].Runs = [];
        Shot("24-limits-unknown");
        System.Text.Json.JsonElement Json(string s) => System.Text.Json.JsonDocument.Parse(s).RootElement;
        Check(
            "Limits: Claude",
            ClaudeChat.ParseLimits(
                Json(
                    """{"type":"control_response","response":{"response":{"rate_limits":{"five_hour":{"utilization":35,"resets_at":"2099-12-24T17:10:00+00:00"},"seven_day":null}}}}"""
                )
            )
                is { Session: { Used: 0.35, Now: 0.35 }, Week: null }
        );
        Check(
            "Limits: Claude zero session and precise weekly usage",
            ClaudeChat.ParseLimits(
                Json(
                    """{"response":{"response":{"rate_limits":{"five_hour":{"utilization":0},"seven_day":{"utilization_precise":56.7}}}}}"""
                )
            )
                is { Session.Used: 0, Week.Used: > 0.566 and < 0.568 }
        );
        Check(
            "Limits: empty Claude response is retried",
            ClaudeChat.ParseLimits(Json("""{"response":{"response":{"rate_limits":{"five_hour":{}}}}}""")) == null
        );
        Check(
            "Limits: ChatGPT, even with only the weekly window",
            ChatGptChat.ParseLimits(
                Json(
                    """{"id":2,"result":{"rateLimits":{"primary":{"usedPercent":41,"windowDurationMins":10080,"resetsAt":4000000000},"secondary":null}}}"""
                )
            )
                is { Session: null, Week.Used: 0.41 }
        );
        Check("Limits: empty again after the reset", new Limit(0.8, DateTimeOffset.Now.AddMinutes(-1)).Now == 0);
        const string Head = "{\"type\":\"session_meta\",\"payload\":{\"cwd\":\"C:\\\\coding\\\\notch\",\"originator\":\"codex\"}}";
        string Line(string type) => "{\"timestamp\":\"x\",\"type\":\"event_msg\",\"payload\":{\"type\":\"" + type + "\"}}\n";
        Check(
            "Status: Codex working, done, aborted, own sessions hidden",
            ChatGptChat.ParseLog("a", Head, Line("task_complete") + Line("task_started")).Run is { State: RunState.Busy, Name: "notch" }
                && ChatGptChat.ParseLog("a", Head, Line("task_started") + Line("task_complete")).Run?.State == RunState.Idle
                && ChatGptChat.ParseLog("a", Head, Line("task_started") + Line("turn_aborted")).Run?.State == RunState.Idle
                && ChatGptChat.ParseLog("a", Head.Replace("\"codex\"", "\"notch\""), Line("task_started")).Run == null
        );
        var told = new List<string>();
        var watch = new ClaudeChat(Settings.Load());
        watch.Attention += r => told.Add(r.Id + r.State);
        var t0 = DateTime.UtcNow;
        watch.Apply([new("long", "", RunState.Busy), new("short", "", RunState.Idle), new("question", "", RunState.Busy)], t0);
        watch.Apply(
            [new("long", "", RunState.Busy), new("short", "", RunState.Busy), new("question", "", RunState.Waiting)],
            t0.AddSeconds(30)
        );
        watch.Apply(
            [new("long", "", RunState.Idle), new("short", "", RunState.Idle), new("question", "", RunState.Waiting)],
            t0.AddSeconds(35)
        );
        Check("Status: reports long work and questions, not short replies", told.SequenceEqual(["questionWaiting", "longIdle"]));

        return Task.CompletedTask;
    }

    async Task Chat()
    {
        // Claude with recorded lines
        _window.Open(Page.Chat);
        Shot("16-claude-empty");
        var c = _window.Chat;
        string Delta(string t) =>
            System.Text.Json.JsonSerializer.Serialize(
                new { type = "stream_event", @event = new { type = "content_block_delta", delta = new { type = "text_delta", text = t } } }
            );
        c.Messages.Add(new(ChatRole.User, "How do I find out which process is using port 3000?"));
        c.Handle("""{"type":"system","subtype":"init","session_id":"abc"}""");
        c.Handle(
            Delta(
                "You can do this with **PowerShell**:\n\n```powershell\nGet-Process -Id (Get-NetTCPConnection -LocalPort 3000).OwningProcess\n```\n\n"
            )
        );
        c.Handle(Delta("- `OwningProcess` is the process id\n- You can then end it with `Stop-Process`"));
        c.Handle(
            """{"type":"stream_event","parent_tool_use_id":"x","event":{"type":"content_block_delta","delta":{"type":"text_delta","text":"SUBAGENT"}}}"""
        );
        c.Handle(
            """{"type":"result","subtype":"success","is_error":false,"result":"","permission_denials":[{"tool_name":"Bash"},{"tool_name":"Bash"}]}"""
        );
        Check(
            "Claude: collects text, hides subagents",
            c.SessionId == "abc" && c.Messages[1].Text.Contains("Stop-Process") && !c.Messages[1].Text.Contains("SUBAGENT")
        );
        Check("Claude: reports denied tools", c.Messages[2] is { Role: ChatRole.Note } n && n.Text.StartsWith("Not allowed: Bash."));
        await Task.Delay(100);
        Shot("17-claude");

        // ChatGPT with recorded lines while the Claude conversation is kept
        _window.ChatInput.Text = "Draft";
        _window.OpenChat("chatgpt");
        Shot("16-chatgpt-empty");
        var g = _window.Chat;
        string Event(string method, object p) => System.Text.Json.JsonSerializer.Serialize(new { method, @params = p });
        g.Messages.Add(new(ChatRole.User, "How do I find out which process is using port 3000?"));
        g.Handle("""{"id":2,"result":{"thread":{"id":"t1"}}}""");
        g.Handle(Event("item/started", new { threadId = "t1", item = new { type = "agentMessage" } }));
        g.Handle(
            Event(
                "item/agentMessage/delta",
                new { threadId = "t1", delta = "With **PowerShell**:\n\n```powershell\nGet-NetTCPConnection -LocalPort 3000\n```" }
            )
        );
        g.Handle(Event("item/agentMessage/delta", new { threadId = "other", delta = "SUBAGENT" }));
        await Task.Delay(100);
        Check(
            "ChatGPT: collects text, hides subagents",
            g.SessionId == "t1"
                && g.Messages.Count == 2
                && g.Messages[1].Text.Contains("NetTCP")
                && !g.Messages[1].Text.Contains("SUBAGENT")
        );
        Shot("17-chatgpt");
        g.Handle("""{"id":7,"method":"mcpServer/elicitation/request","params":{"threadId":"t1","serverName":"brain"}}""");
        g.Handle(Event("turn/completed", new { threadId = "t1", turn = new { status = "completed" } }));
        Check("Chat: every conversation has its own draft", _window.ChatInput.Text == "");
        _window.OpenChat("claude");
        Check(
            "Chat: switching keeps conversation and draft",
            _window.Chat == c && _window.ChatList.Children.Count == 3 && _window.ChatInput.Text == "Draft"
        );
        _window.ChatInput.Text = "";
        g.Reset();
        c.Reset();
    }

    /// <summary>Really asks the installed CLIs for limits and sessions. This does not use up the allowance.</summary>
    async Task Clis()
    {
        foreach (var a in _window.Chats)
        {
            if (!a.Installed)
            {
                _log.Add($"     {a.Name}: CLI not installed, skipped");
                continue;
            }
            await Task.WhenAll(a.RefreshLimits(TimeSpan.Zero), a.RefreshRuns());
            _log.Add(
                $"     {a.Name}: 5 hr {a.Limits?.Session?.Used:P0}, week {a.Limits?.Week?.Used:P0}, sessions {a.Runs.Count}, active {a.Runs.Count(r => r.State != RunState.Idle)}"
            );
            Check($"Limits: {a.Name} really answers", a.Limits?.Session != null || a.Limits?.Week != null);
        }
    }

    async Task Live(string agent)
    {
        _window.OpenChat(agent);
        var c = _window.Chat;
        async Task Until(Func<bool> done, int seconds)
        {
            for (var i = 0; i < seconds * 10 && !done(); i++)
                await Task.Delay(100);
        }
        await c.SendAsync("The word is Grüezi, I will ask for it in a moment. Do not save anything. Reply only with: ok");
        await Until(() => !c.Busy, 60);
        await c.SendAsync("Which word? Reply with the word only.");
        await Until(() => !c.Busy, 60);
        _log.Add("     " + string.Join(" | ", c.Messages.Select(x => $"{x.Role}: {x.Text}")));
        Check($"{c.Name} live: conversation with umlauts and memory", c.Messages.Count == 4 && c.Messages[3].Text.Contains("Grüezi"));
        await c.SendAsync("Write an 800-word essay about mountains.");
        await Until(() => c.Status == "Writing …", 60);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await Task.WhenAny(c.StopAsync(), Until(() => !c.Busy, 10));
        Check(
            $"{c.Name} live: stopping works ({clock.ElapsedMilliseconds} ms)",
            !c.Busy && c.Messages[^1].Text == "Stopped." && c.SessionId != null
        );
        await c.SendAsync("And which word was it at the beginning? Only the word.");
        await Until(() => !c.Busy, 60);
        Check($"{c.Name} live: continues after stopping", c.Messages[^1].Text.Contains("Grüezi"));
        Shot($"18-{agent}-live");
        c.Dispose();
        c.Reset();
    }
}
