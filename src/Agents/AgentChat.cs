using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;

namespace Notch;

/// <summary>
/// A conversation with an installed CLI: one running process, one line of JSON per message.
/// All events arrive on the UI thread.
/// </summary>
public abstract partial class AgentChat(string id, string name) : IDisposable
{
    protected static string Style => T("You are replying in a small popup at the edge of the screen. Keep it short and avoid tables.");

    Process? _proc;
    ChatMessage? _answer;
    string _lastError = "";
    protected bool Stopping { get; private set; }

    /// <summary>Id of the widget.</summary>
    public string Id { get; } = id;
    public string Name { get; } = name;
    public ObservableCollection<ChatMessage> Messages { get; } = [];
    public string? SessionId { get; protected set; }
    public bool Busy { get; private set; }
    public string Status { get; private set; } = "";

    /// <summary>Unsent text in the input box while the other conversation is open.</summary>
    public string Draft { get; set; } = "";

    /// <summary>There is a reply nobody has seen yet.</summary>
    public bool Unread { get; set; }
    public event Action? Changed;

    /// <summary>The reply is complete (true) or failed (false).</summary>
    public event Action<bool>? Finished;

    protected static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>Folder from the settings, empty for the user folder.</summary>
    protected abstract string? SavedFolder { get; set; }
    public string Folder => Directory.Exists(SavedFolder) ? SavedFolder! : Home;

    protected abstract string? FindCli();
    public bool Installed => FindCli() != null;
    protected abstract string Missing { get; }
    protected abstract IEnumerable<string> Arguments();
    protected abstract IEnumerable<string> ResumeArguments(string session);

    protected virtual void Prepare(ProcessStartInfo info) { }

    protected abstract Task SendCore(string text, bool started);
    protected abstract Task InterruptCore();

    /// <summary>Handles one line of CLI output.</summary>
    internal abstract void Handle(string line);

    /// <summary>Every folder the CLIs may live in. When started as an app, Notch often sees only part of the PATH.</summary>
    static IEnumerable<string> SearchPath =>
        (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(d => d.Trim('"'))
            .Prepend(Path.Combine(Home, ".local", "bin"))
            .Concat(Platform.Current.CliFolders)
            .Distinct();

    protected static string? InPath(string name) =>
        SearchPath.SelectMany(d => Platform.Current.CliNames(name).Select(f => Path.Combine(d, f))).FirstOrDefault(File.Exists);

    /// <summary>The CLI ties a conversation to its folder, so moving starts a new one.</summary>
    public void MoveTo(string folder)
    {
        SavedFolder = folder;
        Reset();
    }

    public async Task SendAsync(string text)
    {
        if (Busy || string.IsNullOrWhiteSpace(text))
            return;
        Messages.Add(new(ChatRole.User, text.Trim()));
        _answer = null;
        Stopping = false;
        SetState(true, T("Thinking …"));
        try
        {
            var started = _proc is not { HasExited: false };
            if (started && !Start())
                return;
            await SendCore(text.Trim(), started);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log.Write($"{Name}: sending", e);
            Fail(T("{0} could not be started. {1}", Name, e.Message));
        }
    }

    bool Start()
    {
        if (FindCli() is not { } cli)
        {
            Fail(Missing);
            return false;
        }
        _lastError = "";
        var p = _proc = Process.Start(Info(cli, Arguments()))!;
        _ = ReadErrors(p);
        _ = ReadOutput(p);
        return true;
    }

    protected async Task Write(object message)
    {
        if (_proc is not { } p)
            return;
        await p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(message));
        await p.StandardInput.FlushAsync();
    }

    async Task ReadErrors(Process p)
    {
        try
        {
            while (await p.StandardError.ReadLineAsync() is { } line)
                if (_proc == p && line.Trim() != "")
                    _lastError = line.Trim();
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
    }

    async Task ReadOutput(Process p)
    {
        try
        {
            while (await p.StandardOutput.ReadLineAsync() is { } line)
            {
                if (_proc != p)
                    return;
                try
                {
                    Handle(line);
                }
                catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException)
                {
                    Log.Write($"{Name}: reading the reply", e);
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
        if (_proc != p)
            return;
        _proc = null;
        if (!Busy)
            return;
        // The CLI ended without a result. The conversation may not be resumable, so start fresh.
        SessionId = null;
        if (Stopping)
            Stopped();
        else
            Fail(_lastError == "" ? T("{0} quit unexpectedly.", Name) : _lastError);
    }

    // ---------- Building blocks for Handle ----------

    protected static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    protected bool HasAnswer => _answer != null;

    protected void Append(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return;
        if (_answer == null)
            Messages.Add(_answer = new(ChatRole.Agent));
        _answer.Text += text;
        if (Status != T("Writing …"))
            Show(T("Writing …"));
    }

    /// <summary>A new block of text begins within the same reply.</summary>
    protected void Break()
    {
        if (_answer is { Text: not "" } a)
            a.Text += "\n\n";
    }

    protected void Show(string status)
    {
        if (!Stopping)
            SetState(Busy, status);
    }

    protected void Stopped()
    {
        Note(T("Stopped."));
        SetState(false);
    }

    protected void Done(IEnumerable<string?> denied)
    {
        var names = denied.Where(x => x != null).Distinct().ToArray();
        if (names.Length > 0)
            Note(T("Not allowed: {0}. You can approve it in the terminal.", string.Join(", ", names)));
        SetState(false);
        Finished?.Invoke(true);
    }

    protected void Fail(string text)
    {
        Note(text);
        SetState(false);
        Finished?.Invoke(false);
    }

    void Note(string text) => Messages.Add(new(ChatRole.Note, text));

    void SetState(bool busy, string status = "")
    {
        Busy = busy;
        Status = busy ? status : "";
        Changed?.Invoke();
    }

    // ---------- Control ----------

    public async Task StopAsync()
    {
        if (!Busy || Stopping || _proc is not { } p)
            return;
        Stopping = true;
        SetState(true, T("Stopping …"));
        try
        {
            await InterruptCore();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            Log.Write($"{Name}: stopping", e);
        }
        await Task.Delay(3000);
        if (_proc == p && Stopping && Busy)
            Kill(p);
    }

    /// <summary>Forgets the conversation in Notch. It stays available in the CLI.</summary>
    public void Reset()
    {
        Dispose();
        SessionId = null;
        _answer = null;
        Unread = false;
        Messages.Clear();
        SetState(false);
    }

    /// <summary>Opens the same conversation in the full CLI and lets go of it here.</summary>
    public bool OpenInTerminal()
    {
        if (FindCli() is not { } cli)
        {
            Note(Missing);
            return false;
        }
        string[] resume = SessionId != null && Messages.Count > 0 ? ResumeArguments(SessionId).ToArray() : [];
        Dispose();
        Platform.Current.OpenTerminal(Folder, cli, resume);
        Reset();
        return true;
    }

    void Kill(Process p)
    {
        try
        {
            if (!p.HasExited)
                p.Kill(true);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException)
        {
            Log.Write($"{Name}: ending", e);
        }
    }

    public void Dispose()
    {
        var p = _proc;
        _proc = null;
        if (p != null)
            Kill(p);
    }
}
