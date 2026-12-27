using System.Net;
using System.Security.Cryptography;

namespace Notch;

/// <summary>Looking for, checking and installing a new version, against an invented GitHub.</summary>
internal sealed partial class SelfTest
{
    sealed class FakeGitHub(Func<string, byte[]?> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop) =>
            Task.FromResult(
                answer(request.RequestUri!.ToString()) is { } body
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
                    : new HttpResponseMessage(HttpStatusCode.NotFound)
            );
    }

    async Task Updating()
    {
        static string Json(string tag, string sha) =>
            $$"""{"tag_name":"{{tag}}","assets":[{"name":"other.zip","browser_download_url":"https://x/other","digest":null},{"name":"mine.zip","browser_download_url":"https://x/mine","digest":"sha256:{{sha}}"}]}""";

        Check(
            "Updates: finds the file for this system",
            Updates.Parse(Json("v1.2", "ab"), "mine.zip") == new Release(new(1, 2, 0), "https://x/mine", "ab")
        );
        Check("Updates: a system without a file only learns the version", Updates.Parse(Json("v1.2.3", "ab"), null) is { Url: null });
        Check("Updates: 0.10 is newer than 0.9", Updates.Parse(Json("v0.10.0", ""), null).Version > new Version(0, 9, 0));

        var tag = "v99.0.0";
        var online = true;
        var body = RandomNumberGenerator.GetBytes(300_000);
        var found = 0;
        var updates = new Updates(
            () => true,
            new FakeGitHub(url =>
                !online ? null
                : url == Updates.Api ? System.Text.Encoding.UTF8.GetBytes(Json(tag, ""))
                : body
            )
        );
        updates.Found += _ => found++;
        await updates.CheckAsync();
        await updates.CheckAsync();
        Check("Updates: a new version is reported once", updates.State == UpdateState.Available && found == 1);
        online = false;
        await updates.CheckAsync();
        Check("Updates: being offline does not take it back", updates is { State: UpdateState.Available, Latest: not null });
        online = true;
        tag = $"v{Updates.Installed}";
        await updates.CheckAsync();
        Check("Updates: the installed version is up to date", updates is { State: UpdateState.Current, Latest: null });
        online = false;
        await updates.CheckAsync();
        Check("Updates: says when GitHub does not answer", updates.State == UpdateState.CheckFailed);
        online = true;

        var asked = 0;
        var connected = false;
        Updates AtStart(bool on) =>
            new(
                () => on,
                new FakeGitHub(_ =>
                {
                    asked++;
                    return connected ? System.Text.Encoding.UTF8.GetBytes(Json(tag, "")) : null;
                })
            );
        var start = AtStart(true);
        var early = await start.CheckAtStartAsync();
        connected = true;
        Check("Updates: tries again if there is no network yet", !early && await start.CheckAtStartAsync() && asked == 2);
        Check("Updates: looks only once per start", await start.CheckAtStartAsync() && asked == 2);
        Check("Updates: does not look when turned off", await AtStart(false).CheckAtStartAsync() && asked == 2);
        connected = false;
        start = AtStart(true);
        var tries = 1;
        while (tries < 20 && !await start.CheckAtStartAsync())
            tries++;
        Check("Updates: gives up after five attempts", tries == 5);

        var folder = Path.Combine(_data, "download");
        var good = new Release(new(99, 0, 0), "https://x/mine", Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant());
        Check("Updates: the download is complete", File.ReadAllBytes(await updates.DownloadAsync(good, folder)).SequenceEqual(body));
        Check("Updates: a changed download is refused", await Refused(good with { Sha256 = new('0', 64) }));
        Check("Updates: a download without a checksum is refused", await Refused(good with { Sha256 = null }));

        string from = Path.Combine(_data, "from"),
            to = Path.Combine(_data, "to");
        Put(from, "Notch", "new");
        Put(from, "sub/lib", "new");
        Put(to, "Notch", "old");
        Put(to, "mine.txt", "mine");
        Updates.Replace(from, to);
        Check(
            "Updates: replaces its own files and leaves others alone",
            Read("Notch") == "new" && Read("sub/lib") == "new" && Read("mine.txt") == "mine" && Directory.GetFiles(to).Length == 2
        );
        // A folder in the place of a file makes the last step fail.
        Put(from, "Notch", "newer");
        Put(from, "extra", "newer");
        Put(from, "sub/zz/lib", "newer");
        Put(to, "sub/zz", "in the way");
        var failed = false;
        try
        {
            Updates.Replace(from, to);
        }
        catch (IOException)
        {
            failed = true;
        }
        Check(
            "Updates: a failed update puts everything back",
            failed && Read("Notch") == "new" && !File.Exists(Path.Combine(to, "extra")) && !File.Exists(Path.Combine(to, "Notch.old"))
        );

        async Task<bool> Refused(Release release)
        {
            try
            {
                await updates.DownloadAsync(release, folder);
                return false;
            }
            catch (InvalidDataException)
            {
                return true;
            }
        }

        static void Put(string folder, string name, string text)
        {
            var path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        string Read(string name) => File.ReadAllText(Path.Combine(to, name));
    }
}
