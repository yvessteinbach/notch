using Avalonia.Media.Imaging;

namespace Notch;

internal sealed record AppEntry(string Id, string Name)
{
    static readonly string[] NotApps = [".html", ".htm", ".txt", ".chm", ".pdf", ".url", ".rtf"];
    static readonly Dictionary<string, Bitmap> Icons = [];

    public static async Task<List<AppEntry>> AllAsync() =>
        (await Platform.Current.AppsAsync()).DistinctBy(a => a.Id).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    internal static bool IsApp(string id, string name) =>
        !id.Contains("://")
        && !id.Contains('|')
        && !NotApps.Any(x => id.EndsWith(x, StringComparison.OrdinalIgnoreCase))
        && !name.Contains("uninstall", StringComparison.OrdinalIgnoreCase)
        && !name.Contains("deinstall", StringComparison.OrdinalIgnoreCase);

    public async Task<Bitmap?> IconAsync()
    {
        if (Icons.TryGetValue(Id, out var known))
            return known;
        var icon = await Task.Run(() => Platform.Current.AppIcon(Id, 96));
        if (icon != null)
            Icons[Id] = icon;
        return icon;
    }

    public void Launch() => Platform.Current.Launch(this);
}
