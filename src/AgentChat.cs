using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;

namespace Notch;

public enum ChatRole { User, Agent, Note }

public sealed class ChatMessage(ChatRole role, string text = "") : Observable
{
    string _text = text;
    public ChatRole Role { get; } = role;
    public string Text { get => _text; set { _text = value; Raise(nameof(Text)); } }
}

/// <summary>
/// Gespräch mit einer installierten CLI: ein laufender Prozess, eine JSON-Zeile pro Nachricht.
/// Alle Ereignisse kommen auf dem UI-Thread an.
/// </summary>
public abstract partial class AgentChat(string id, string name) : IDisposable
{
    protected static string Style => T("Du antwortest in einem kleinen Popup am Bildschirmrand. Fasse dich kurz und verzichte auf Tabellen.");

    Process? _proc;
    ChatMessage? _answer;
    string _lastError = "";
    protected bool Stopping { get; private set; }

    /// <summary>Kennung des Widgets.</summary>
    public string Id { get; } = id;
    public string Name { get; } = name;
    public ObservableCollection<ChatMessage> Messages { get; } = [];
    public string? SessionId { get; protected set; }
    public bool Busy { get; private set; }
    public string Status { get; private set; } = "";
    /// <summary>Angefangener Text im Eingabefeld, solange das andere Gespräch offen ist.</summary>
    public string Draft { get; set; } = "";
    /// <summary>Es gibt eine Antwort, die noch niemand gesehen hat.</summary>
    public bool Unread { get; set; }
    public event Action? Changed;
    /// <summary>Antwort fertig (true) oder fehlgeschlagen (false).</summary>
    public event Action<bool>? Finished;

    protected static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    /// <summary>Ordner aus den Einstellungen, leer für den Benutzerordner.</summary>
    protected abstract string? SavedFolder { get; set; }
    public string Folder => Directory.Exists(SavedFolder) ? SavedFolder! : Home;

    protected abstract string? FindCli();
    protected abstract string Missing { get; }
    protected abstract IEnumerable<string> Arguments();
    protected abstract IEnumerable<string> ResumeArguments(string session);
    protected virtual void Prepare(ProcessStartInfo info) { }
    protected abstract Task SendCore(string text, bool started);
    protected abstract Task InterruptCore();
    /// <summary>Verarbeitet eine Zeile der CLI.</summary>
    internal abstract void Handle(string line);

    protected static string? InPath(params string[] files) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Prepend(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm")).Prepend(Path.Combine(Home, ".local", "bin"))
            .SelectMany(d => files.Select(f => Path.Combine(d.Trim('"'), f))).FirstOrDefault(File.Exists);

    /// <summary>Ein Gespräch gehört in der CLI zu seinem Ordner, darum beginnt ein neues.</summary>
    public void MoveTo(string folder) { SavedFolder = folder; Reset(); }

    public async Task SendAsync(string text)
    {
        if (Busy || string.IsNullOrWhiteSpace(text)) return;
        Messages.Add(new(ChatRole.User, text.Trim()));
        _answer = null;
        Stopping = false;
        SetState(true, T("Denkt nach …"));
        try
        {
            var started = _proc is not { HasExited: false };
            if (started && !Start()) return;
            await SendCore(text.Trim(), started);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log.Write($"{Name} senden", e);
            Fail(T("{0} liess sich nicht starten. {1}", Name, e.Message));
        }
    }

    bool Start()
    {
        if (FindCli() is not { } cli) { Fail(Missing); return false; }
        _lastError = "";
        var p = _proc = Process.Start(Info(cli, Arguments()))!;
        _ = ReadErrors(p);
        _ = ReadOutput(p);
        return true;
    }

    protected async Task Write(object message)
    {
        if (_proc is not { } p) return;
        await p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(message));
        await p.StandardInput.FlushAsync();
    }

    async Task ReadErrors(Process p)
    {
        try { while (await p.StandardError.ReadLineAsync() is { } line) if (_proc == p && line.Trim() != "") _lastError = line.Trim(); }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
    }

    async Task ReadOutput(Process p)
    {
        try
        {
            while (await p.StandardOutput.ReadLineAsync() is { } line)
            {
                if (_proc != p) return;
                try { Handle(line); }
                catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException) { Log.Write($"{Name}-Antwort lesen", e); }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
        if (_proc != p) return;
        _proc = null;
        if (!Busy) return;
        // Ohne Ergebnis beendet: Das Gespräch lässt sich vielleicht nicht fortsetzen, also frisch beginnen.
        SessionId = null;
        if (Stopping) Stopped();
        else Fail(_lastError == "" ? T("{0} wurde unerwartet beendet.", Name) : _lastError);
    }

    // ---------- Bausteine für Handle ----------

    protected static string? Str(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    protected bool HasAnswer => _answer != null;
    protected void Append(string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (_answer == null) Messages.Add(_answer = new(ChatRole.Agent));
        _answer.Text += text;
        if (Status != T("Schreibt …")) Show(T("Schreibt …"));
    }
    /// <summary>Ein neuer Textblock derselben Antwort beginnt.</summary>
    protected void Break() { if (_answer is { Text: not "" } a) a.Text += "\n\n"; }
    protected void Show(string status) { if (!Stopping) SetState(Busy, status); }
    protected void Stopped() { Note(T("Gestoppt.")); SetState(false); }
    protected void Done(IEnumerable<string?> denied)
    {
        var names = denied.Where(x => x != null).Distinct().ToArray();
        if (names.Length > 0) Note(T("Nicht erlaubt: {0}. Im Terminal kannst du es freigeben.", string.Join(", ", names)));
        SetState(false);
        Finished?.Invoke(true);
    }
    protected void Fail(string text) { Note(text); SetState(false); Finished?.Invoke(false); }
    void Note(string text) => Messages.Add(new(ChatRole.Note, text));
    void SetState(bool busy, string status = "") { Busy = busy; Status = busy ? status : ""; Changed?.Invoke(); }

    // ---------- Steuern ----------

    public async Task StopAsync()
    {
        if (!Busy || Stopping || _proc is not { } p) return;
        Stopping = true;
        SetState(true, T("Stoppt …"));
        try { await InterruptCore(); }
        catch (Exception e) when (e is IOException or InvalidOperationException) { Log.Write($"{Name} stoppen", e); }
        await Task.Delay(3000);
        if (_proc == p && Stopping && Busy) Kill(p);
    }

    /// <summary>Vergisst das Gespräch in der Notch. In der CLI bleibt es erreichbar.</summary>
    public void Reset()
    {
        Dispose();
        SessionId = null;
        _answer = null;
        Unread = false;
        Messages.Clear();
        SetState(false);
    }

    /// <summary>Öffnet dasselbe Gespräch in der vollen CLI und gibt es hier frei.</summary>
    public bool OpenInTerminal()
    {
        if (FindCli() is not { } cli) { Note(Missing); return false; }
        string[] resume = SessionId != null && Messages.Count > 0 ? ResumeArguments(SessionId).ToArray() : [];
        Dispose();
        try
        {
            var wt = new ProcessStartInfo("wt.exe") { UseShellExecute = true };
            foreach (var a in new[] { "-d", Folder, cli }.Concat(resume)) wt.ArgumentList.Add(a);
            Process.Start(wt);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Kein Windows Terminal: direkt in einem Konsolenfenster.
            var direct = new ProcessStartInfo(cli) { UseShellExecute = true, WorkingDirectory = Folder };
            foreach (var a in resume) direct.ArgumentList.Add(a);
            Process.Start(direct);
        }
        Reset();
        return true;
    }

    void Kill(Process p)
    {
        try { if (!p.HasExited) p.Kill(true); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { Log.Write($"{Name} beenden", e); }
    }

    public void Dispose()
    {
        var p = _proc;
        _proc = null;
        if (p != null) Kill(p);
    }
}
