using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Notch;

/// <summary>Limits and running sessions. Nothing here sends a message to a model.</summary>
public abstract partial class AgentChat
{
    static readonly TimeSpan Retry = TimeSpan.FromMinutes(1);
    bool _asking,
        _looking;
    DateTime _asked;
    int _failures;
    readonly Dictionary<string, DateTime> _busySince = [];

    public Limits? Limits { get; internal set; }
    public IReadOnlyList<AgentRun> Runs { get; internal set; } = [];
    public event Action? StatusChanged;

    /// <summary>A session finished after working for a while, or is waiting for an answer.</summary>
    public event Action<AgentRun>? Attention;

    /// <summary>The last attempt brought no limits, and there are no older ones.</summary>
    public bool LimitsFailed => Limits == null && _failures > 0;

    protected abstract Task<Limits?> ReadLimits();

    /// <summary>Runs in the background, so it may read files.</summary>
    protected abstract IEnumerable<AgentRun> ReadRuns();

    public async Task RefreshLimits(TimeSpan maxAge)
    {
        // Right after the computer has started, the first attempt often fails. Do not leave the widget empty for long.
        if (LimitsFailed && _failures < 5)
        {
            var retry = _failures == 1 ? TimeSpan.FromSeconds(15) : Retry;
            if (maxAge > retry)
                maxAge = retry;
        }
        if (_asking || DateTime.UtcNow - _asked < maxAge)
            return;
        _asking = true;
        try
        {
            // On failure the last known values stay.
            if (await ReadLimits() is { } fresh)
                (Limits, _failures) = (fresh, 0);
            else
                _failures++;
        }
        catch (Exception e)
            when (e
                    is IOException
                        or JsonException
                        or InvalidOperationException
                        or KeyNotFoundException
                        or System.ComponentModel.Win32Exception
                        or OperationCanceledException
            )
        {
            _failures++;
            Log.Write($"{Name}: limits", e);
        }
        finally
        {
            _asking = false;
            _asked = DateTime.UtcNow;
        }
        StatusChanged?.Invoke();
    }

    public async Task RefreshRuns()
    {
        if (_looking)
            return;
        _looking = true;
        try
        {
            var own = SessionId;
            Apply(await Task.Run(() => ReadRuns().Where(r => r.Id != own).ToList()), DateTime.UtcNow);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Write($"{Name}: sessions", e);
        }
        finally
        {
            _looking = false;
        }
    }

    internal void Apply(List<AgentRun> now, DateTime at)
    {
        var before = Runs.ToDictionary(r => r.Id, r => r.State);
        if (now.SequenceEqual(Runs))
            return;
        Runs = now;
        StatusChanged?.Invoke();
        foreach (var r in now)
        {
            var known = before.TryGetValue(r.Id, out var was);
            if (r.State == RunState.Busy)
            {
                if (was != RunState.Busy)
                    _busySince.TryAdd(r.Id, at);
                continue;
            }
            var worked = _busySince.Remove(r.Id, out var since) ? at - since : TimeSpan.Zero;
            // Short replies need no notification, the user is still watching.
            if (known && was != r.State && (r.State == RunState.Waiting || was == RunState.Busy && worked > TimeSpan.FromSeconds(20)))
                Attention?.Invoke(r);
        }
    }

    ProcessStartInfo Info(string cli, IEnumerable<string> arguments)
    {
        var utf8 = new UTF8Encoding(false);
        var info = new ProcessStartInfo(cli)
        {
            WorkingDirectory = Folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = utf8,
            StandardOutputEncoding = utf8,
            StandardErrorEncoding = utf8,
        };
        foreach (var a in arguments)
            info.ArgumentList.Add(a);
        info.Environment["PATH"] = string.Join(Path.PathSeparator, SearchPath);
        Prepare(info);
        return info;
    }

    /// <summary>Starts the CLI briefly, asks and waits for the one matching answer.</summary>
    protected async Task<JsonElement?> Ask(
        string[] arguments,
        object[] messages,
        Func<JsonElement, bool> isAnswer,
        Func<JsonElement, bool>? initialized = null
    )
    {
        if (FindCli() is not { } cli)
            return null;
        var info = Info(cli, arguments);
        // Usage belongs to the account and must work even when a project folder is unavailable.
        info.WorkingDirectory = Home;
        using var p = Process.Start(info)!;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        try
        {
            var error = "";
            p.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                    error = e.Data.Trim();
            };
            p.BeginErrorReadLine();
            async Task Send(int start, int end)
            {
                for (var i = start; i < end; i++)
                    await p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(messages[i]));
                await p.StandardInput.FlushAsync();
            }
            await Send(0, initialized == null ? messages.Length : 1);
            while (await p.StandardOutput.ReadLineAsync(limit.Token) is { } line)
            {
                if (!line.StartsWith('{'))
                    continue;
                using var doc = JsonDocument.Parse(line);
                if (initialized != null && initialized(doc.RootElement))
                {
                    initialized = null;
                    await Send(1, messages.Length);
                    continue;
                }
                if (isAnswer(doc.RootElement))
                    return doc.RootElement.Clone();
            }
            throw new IOException(error == "" ? "The CLI ended without an answer" : error);
        }
        finally
        {
            Kill(p);
        }
    }

    protected static double Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

    protected static bool Has(JsonElement e, string name, out JsonElement value) =>
        e.TryGetProperty(name, out value) && value.ValueKind == JsonValueKind.Object;
}
