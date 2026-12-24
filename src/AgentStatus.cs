using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Notch;

/// <summary>Verbrauchter Anteil eines Kontingents, 0 bis 1.</summary>
public readonly record struct Limit(double Used, DateTimeOffset? Resets)
{
    /// <summary>Nach dem Zurücksetzen gilt der alte Stand nicht mehr.</summary>
    public double Now => Resets < DateTimeOffset.Now ? 0 : Math.Clamp(Used, 0, 1);
}

public sealed record Limits(Limit? Session, Limit? Week);

public enum RunState { Idle, Busy, Waiting }

/// <summary>Eine laufende Session der CLI, egal in welchem Fenster.</summary>
public sealed record AgentRun(string Id, string Name, RunState State);

/// <summary>Limits und laufende Sessions. Nichts davon schickt eine Nachricht an ein Modell.</summary>
public abstract partial class AgentChat
{
    bool _asking, _looking;
    DateTime _asked;
    readonly Dictionary<string, DateTime> _busySince = [];

    public Limits? Limits { get; internal set; }
    public IReadOnlyList<AgentRun> Runs { get; internal set; } = [];
    public event Action? StatusChanged;
    /// <summary>Eine Session ist nach längerer Arbeit fertig oder wartet auf eine Antwort.</summary>
    public event Action<AgentRun>? Attention;

    protected abstract Task<Limits?> ReadLimits();
    /// <summary>Läuft im Hintergrund, darf also Dateien lesen.</summary>
    protected abstract IEnumerable<AgentRun> ReadRuns();

    public async Task RefreshLimits(TimeSpan maxAge)
    {
        if (_asking || DateTime.UtcNow - _asked < maxAge) return;
        _asking = true;
        try
        {
            // Bei einem Fehler bleibt der letzte Stand stehen.
            if (await ReadLimits() is { } fresh) Limits = fresh;
            StatusChanged?.Invoke();
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidOperationException or KeyNotFoundException or System.ComponentModel.Win32Exception or OperationCanceledException) { Log.Write($"{Name}: Limits", e); }
        finally { _asking = false; _asked = DateTime.UtcNow; }
    }

    public async Task RefreshRuns()
    {
        if (_looking) return;
        _looking = true;
        try
        {
            var own = SessionId;
            Apply(await Task.Run(() => ReadRuns().Where(r => r.Id != own).ToList()), DateTime.UtcNow);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException) { Log.Write($"{Name}: Sessions", e); }
        finally { _looking = false; }
    }

    internal void Apply(List<AgentRun> now, DateTime at)
    {
        var before = Runs.ToDictionary(r => r.Id, r => r.State);
        if (now.SequenceEqual(Runs)) return;
        Runs = now;
        StatusChanged?.Invoke();
        foreach (var r in now)
        {
            var known = before.TryGetValue(r.Id, out var was);
            if (r.State == RunState.Busy) { if (was != RunState.Busy) _busySince.TryAdd(r.Id, at); continue; }
            var worked = _busySince.Remove(r.Id, out var since) ? at - since : TimeSpan.Zero;
            // Kurze Antworten liest man ohnehin gerade mit.
            if (known && was != r.State && (r.State == RunState.Waiting || was == RunState.Busy && worked > TimeSpan.FromSeconds(20))) Attention?.Invoke(r);
        }
    }

    ProcessStartInfo Info(string cli, IEnumerable<string> arguments)
    {
        var utf8 = new UTF8Encoding(false);
        var info = new ProcessStartInfo(cli)
        {
            WorkingDirectory = Folder, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = utf8, StandardOutputEncoding = utf8, StandardErrorEncoding = utf8
        };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        info.Environment["PATH"] = string.Join(Path.PathSeparator, SearchPath);
        Prepare(info);
        return info;
    }

    /// <summary>Startet die CLI kurz, stellt Fragen und wartet auf die eine passende Antwort.</summary>
    protected async Task<JsonElement?> Ask(string[] arguments, object[] messages, Func<JsonElement, bool> isAnswer)
    {
        if (FindCli() is not { } cli) return null;
        using var p = Process.Start(Info(cli, arguments))!;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        try
        {
            p.ErrorDataReceived += (_, _) => { };
            p.BeginErrorReadLine();
            foreach (var m in messages) await p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(m));
            await p.StandardInput.FlushAsync();
            while (await p.StandardOutput.ReadLineAsync(limit.Token) is { } line)
            {
                if (!line.StartsWith('{')) continue;
                using var doc = JsonDocument.Parse(line);
                if (isAnswer(doc.RootElement)) return doc.RootElement.Clone();
            }
            return null;
        }
        finally { Kill(p); }
    }

    protected static double Number(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
    protected static bool Has(JsonElement e, string name, out JsonElement value) => e.TryGetProperty(name, out value) && value.ValueKind == JsonValueKind.Object;
}
