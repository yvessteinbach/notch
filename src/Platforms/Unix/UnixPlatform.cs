using Avalonia.Media.Imaging;

namespace Notch;

/// <summary>What macOS and Linux have in common.</summary>
internal abstract class UnixPlatform : Platform
{
    protected static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static readonly string[] Pictures = [".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp"];

    public override Bitmap? Thumbnail(string path, int px)
    {
        if (!Pictures.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            return null;
        try
        {
            using var f = File.OpenRead(path);
            return Bitmap.DecodeToWidth(f, px);
        }
        catch (Exception e)
        {
            Log.Write("Loading a thumbnail", e);
            return null;
        }
    }

    /// <summary>When started as an app the shell's PATH is missing, so look in the usual places of Homebrew, npm and nvm.</summary>
    public override IEnumerable<string> CliFolders
    {
        get
        {
            foreach (
                var d in new[]
                {
                    "/opt/homebrew/bin",
                    "/usr/local/bin",
                    "/usr/bin",
                    $"{Home}/.claude/local",
                    $"{Home}/.npm-global/bin",
                    $"{Home}/.bun/bin",
                    $"{Home}/.volta/bin",
                }
            )
                yield return d;
            var nvm = $"{Home}/.nvm/versions/node";
            if (Directory.Exists(nvm))
                foreach (var d in Directory.GetDirectories(nvm).OrderDescending())
                    yield return Path.Combine(d, "bin");
        }
    }

    protected static string Quote(string s) => "'" + s.Replace("'", "'\\''") + "'";
}
