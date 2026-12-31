using System.Security.Cryptography;
using System.Text.Json;
using Avalonia.Threading;

namespace Notch;

internal enum UpdateState
{
    /// <summary>Not looked yet.</summary>
    Idle,
    Checking,
    Current,
    Available,
    Loading,
    Installing,
    CheckFailed,
    NoRelease,
    InstallFailed,
}

/// <summary>A published release. Without <see cref="Url"/> there is nothing for this system to install.</summary>
internal sealed record Release(Version Version, string? Url, string? Sha256);

/// <summary>Looks for new releases on GitHub. Nothing is downloaded or installed until the user asks for it.</summary>
internal sealed class Updates
{
    const string Repository = "yvessteinbach/notch";

    // "latest" leaves out drafts and pre-releases.
    internal const string Api = $"https://api.github.com/repos/{Repository}/releases/latest";

    /// <summary>For everyone whose copy cannot replace itself.</summary>
    public const string Page = $"https://github.com/{Repository}/releases/latest";

    static readonly TimeSpan Soon = TimeSpan.FromSeconds(20),
        Retry = TimeSpan.FromMinutes(1);
    const int Tries = 5;

    /// <summary>What Notch was started with, for starting the new version the same way.</summary>
    public static string[] Arguments { get; set; } = [];
    public static Version Installed { get; } = Short(typeof(Updates).Assembly.GetName().Version!);

    readonly HttpClient _http;
    readonly DispatcherTimer _timer = new() { Interval = Soon };
    readonly Func<bool> _automatic;
    Version? _announced;
    int _tries;
    bool _stopped;

    public UpdateState State { get; private set; }
    public Release? Latest { get; private set; }
    public int Percent { get; private set; }
    public bool InstallingCopy { get; private set; }
    public bool CopyFailed { get; private set; }
    public bool Busy => InstallingCopy || State is UpdateState.Checking or UpdateState.Loading or UpdateState.Installing;

    public event Action? Changed;

    /// <summary>A new version was found, reported once per version.</summary>
    public event Action<Version>? Found;

    /// <summary>The new version is starting and waits for this one to quit.</summary>
    public event Action? Restarting;

    public Updates(Func<bool> automatic, HttpMessageHandler? handler = null)
    {
        _automatic = automatic;
        // The time limits are set per request, because a download may take much longer than a check.
        _http = new(handler ?? new HttpClientHandler()) { Timeout = Timeout.InfiniteTimeSpan };
        // GitHub rejects requests without a name.
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Notch");
        _timer.Tick += async (_, _) =>
        {
            _timer.Stop();
            if (await CheckAtStartAsync())
                return;
            _timer.Interval = Retry;
            _timer.Start();
        };
    }

    /// <summary>
    /// Looks once per start. Right after the computer has started there may be no network yet, so a failed attempt is repeated a few times.
    /// True if there is nothing left to do.
    /// </summary>
    internal async Task<bool> CheckAtStartAsync()
    {
        // Already looked by hand, or turned off.
        if (!_automatic() || State is not (UpdateState.Idle or UpdateState.CheckFailed))
            return true;
        await CheckAsync();
        return State != UpdateState.CheckFailed || ++_tries >= Tries || _stopped;
    }

    public void Start() => _timer.Start();

    public void Stop()
    {
        _stopped = true;
        _timer.Stop();
    }

    public async Task CheckAsync()
    {
        if (Busy)
            return;
        var before = State;
        Set(UpdateState.Checking);
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var found = await LookupAsync(Platform.Current.UpdatePackage, limit.Token);
            if (found == null)
            {
                Set(Latest != null ? before : UpdateState.NoRelease);
                return;
            }
            if (found.Version <= Installed)
            {
                Latest = null;
                Set(UpdateState.Current);
                return;
            }
            Latest = found;
            Set(UpdateState.Available);
            if (_announced != found.Version)
                Found?.Invoke(_announced = found.Version);
        }
        catch (Exception e)
        {
            Log.Write("Looking for updates", e);
            // Being offline for a moment does not take back what is already known.
            Set(Latest != null ? before : UpdateState.CheckFailed);
        }
    }

    internal async Task<Release?> LookupAsync(string? package, CancellationToken token)
    {
        using var response = await _http.GetAsync(Api, token);
        if (response.StatusCode != System.Net.HttpStatusCode.NotFound)
        {
            response.EnsureSuccessStatusCode();
            return Parse(await response.Content.ReadAsStringAsync(token), package);
        }
        // GitHub may have no designated latest release. A missing repository still fails the second request.
        var list = await _http.GetStringAsync($"https://api.github.com/repos/{Repository}/releases?per_page=100", token);
        using var doc = JsonDocument.Parse(list);
        return doc
            .RootElement.EnumerateArray()
            .Where(r => !r.GetProperty("draft").GetBoolean() && !r.GetProperty("prerelease").GetBoolean())
            .Where(r => Version.TryParse(r.GetProperty("tag_name").GetString()?.TrimStart('v'), out _))
            .Select(r => Parse(r.GetRawText(), package))
            .MaxBy(r => r.Version);
    }

    public async Task InstallCopyAsync()
    {
        var os = Platform.Current;
        if (Busy || os.InstallLocation == null || os.IsInstalled)
            return;
        InstallingCopy = true;
        CopyFailed = false;
        Changed?.Invoke();
        try
        {
            string[] args = ["--updated", $"{Environment.ProcessId}", .. Arguments];
            if (os.Autostart)
                args = ["--updated", $"{Environment.ProcessId}", "--restore-login", .. Arguments];
            await Task.Run(() => os.InstallCopy(args));
            Restarting?.Invoke();
        }
        catch (Exception e)
        {
            Log.Write("Installing Notch", e);
            CopyFailed = true;
        }
        finally
        {
            InstallingCopy = false;
            Changed?.Invoke();
        }
    }

    public async Task InstallAsync()
    {
        if (Latest is not { } release || Busy)
            return;
        if (release.Url == null || release.Sha256 == null)
        {
            Platform.Current.Open(Page);
            return;
        }
        Percent = 0;
        Set(UpdateState.Loading);
        var folder = Path.Combine(Settings.Folder, "update-" + Guid.NewGuid().ToString("N"));
        try
        {
            var progress = new Progress<int>(p =>
            {
                if (State != UpdateState.Loading)
                    return;
                Percent = p;
                Changed?.Invoke();
            });
            var package = await Task.Run(() => DownloadAsync(release, folder, progress));
            Set(UpdateState.Installing);
            await Task.Run(() => Platform.Current.InstallUpdate(package, ["--updated", $"{Environment.ProcessId}", .. Arguments]));
            Restarting?.Invoke();
        }
        catch (Exception e)
        {
            Log.Write("Installing the update", e);
            Set(UpdateState.InstallFailed);
        }
        finally
        {
            Discard(folder);
        }
    }

    /// <summary>Loads the package into an empty folder and checks that it is complete and unchanged.</summary>
    internal async Task<string> DownloadAsync(Release release, string folder, IProgress<int>? progress = null)
    {
        if (release.Sha256 == null)
            throw new InvalidDataException("The release has no checksum");
        Discard(folder);
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "package");
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(30));
        using var answer = await _http.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead, limit.Token);
        answer.EnsureSuccessStatusCode();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var from = await answer.Content.ReadAsStreamAsync(limit.Token))
        await using (var to = File.Create(file))
        {
            var buffer = new byte[128 * 1024];
            long done = 0;
            var last = 0;
            for (int n; (n = await from.ReadAsync(buffer, limit.Token)) > 0; )
            {
                hash.AppendData(buffer, 0, n);
                await to.WriteAsync(buffer.AsMemory(0, n), limit.Token);
                done += n;
                if (answer.Content.Headers.ContentLength is > 0 and var all && (int)(done * 100 / all) is var percent && percent != last)
                    progress?.Report(last = percent);
            }
        }
        if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The download does not match its checksum");
        return file;
    }

    /// <summary>Reads the answer of GitHub. <paramref name="package"/> is the file this system needs, null if there is none.</summary>
    internal static Release Parse(string json, string? package)
    {
        using var doc = JsonDocument.Parse(json);
        var version = Short(Version.Parse(doc.RootElement.GetProperty("tag_name").GetString()!.TrimStart('v')));
        foreach (var asset in doc.RootElement.GetProperty("assets").EnumerateArray())
            if (package != null && asset.GetProperty("name").GetString() == package)
            {
                var digest = asset.TryGetProperty("digest", out var d) ? d.GetString() : null;
                return new(
                    version,
                    asset.GetProperty("browser_download_url").GetString(),
                    digest?.StartsWith("sha256:") == true ? digest[7..] : null
                );
            }
        return new(version, null, null);
    }

    /// <summary>
    /// Puts every file from one folder into another. A running program cannot be overwritten, but it can be renamed.
    /// Files that do not belong to Notch stay untouched, and if anything goes wrong everything is put back.
    /// </summary>
    internal static void Replace(string from, string to, Action? launch = null)
    {
        var done = new List<(string File, bool Existed)>();
        try
        {
            foreach (var source in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(to, Path.GetRelativePath(from, source));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var existed = File.Exists(target);
                if (existed)
                    File.Move(target, target + Old, true);
                done.Add((target, existed));
                File.Move(source, target);
            }
            launch?.Invoke();
        }
        catch
        {
            foreach (var (file, existed) in done)
                if (existed)
                    File.Move(file + Old, file, true);
                else
                    File.Delete(file);
            throw;
        }
        foreach (var (file, _) in done)
            Discard(file + Old);
    }

    const string Old = ".old";

    /// <summary>Windows only lets go of the previous program once it has quit.</summary>
    public static void CleanUp() => Discard(Environment.ProcessPath + Old);

    internal static void Discard(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, true);
            else
                File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>For the self-test, which shows every state.</summary>
    internal void ShowForTest(UpdateState state, Release? latest, int percent = 0)
    {
        (Latest, Percent) = (latest, percent);
        Set(state);
    }

    void Set(UpdateState state)
    {
        State = state;
        Changed?.Invoke();
    }

    /// <summary>Three parts, so that 1.2 and 1.2.0.0 are the same version.</summary>
    static Version Short(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}
