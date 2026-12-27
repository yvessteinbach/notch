using System.Collections.ObjectModel;
using System.IO.Compression;
using Avalonia.Media.Imaging;

namespace Notch;

public sealed class ShelfItem(string path) : Observable
{
    bool _selected;
    Bitmap? _icon;
    public string FullPath { get; } = path;
    public string Name { get; } = Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) is { Length: > 0 } n ? n : path;
    public bool Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            Raise(nameof(Selected));
        }
    }
    public Bitmap? Icon
    {
        get => _icon;
        set
        {
            _icon = value;
            Raise(nameof(Icon));
            Raise(nameof(NoIcon));
        }
    }
    public bool NoIcon => _icon == null;

    /// <summary>Icon while, or if, there is no thumbnail.</summary>
    public string Glyph => Directory.Exists(FullPath) ? "\uE8B7" : "\uE8A5";
    public bool Exists => File.Exists(FullPath) || Directory.Exists(FullPath);
}

/// <summary>Remembers links to files. The originals are never moved or deleted.</summary>
public sealed class Shelf
{
    readonly Settings _settings;
    public ObservableCollection<ShelfItem> Items { get; } = [];

    public Shelf(Settings settings)
    {
        _settings = settings;
        foreach (var f in settings.Files.ToList())
            Insert(f);
        Items.CollectionChanged += (_, _) =>
        {
            _settings.Files = Items.Select(i => i.FullPath).ToList();
            _settings.Save();
        };
    }

    void Insert(string path)
    {
        if (Items.Any(i => i.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase)))
            return;
        var item = new ShelfItem(path);
        if (!item.Exists)
            return;
        Items.Add(item);
        _ = LoadIcon(item);
    }

    static async Task LoadIcon(ShelfItem item)
    {
        // The shell is sometimes not ready yet for files that were just created.
        for (var i = 0; i < 4 && item.Icon == null; i++)
        {
            if (i > 0)
                await Task.Delay(400 * i);
            item.Icon = await Task.Run(() => Platform.Current.Thumbnail(item.FullPath, 96));
        }
    }

    public void Add(IEnumerable<string> paths)
    {
        foreach (var p in paths)
            Insert(p);
    }

    public void RemoveMissing()
    {
        foreach (var i in Items.Where(i => !i.Exists).ToList())
            Items.Remove(i);
    }

    /// <summary>The selection, or everything if nothing is selected.</summary>
    public List<ShelfItem> Targets()
    {
        var sel = Items.Where(i => i.Selected).ToList();
        return sel.Count > 0 ? sel : Items.ToList();
    }

    public static string Unique(string path)
    {
        if (!File.Exists(path))
            return path;
        var stem = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path));
        for (var n = 2; ; n++)
            if (!File.Exists($"{stem} ({n}).zip"))
                return $"{stem} ({n}).zip";
    }

    /// <summary>Packs the files into a ZIP next to the first file.</summary>
    public static async Task<string> ZipAsync(IReadOnlyList<string> paths)
    {
        var dir =
            Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(paths[0]))
            ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var target = Unique(
            Path.Combine(dir, paths.Count == 1 ? Path.GetFileNameWithoutExtension(paths[0]) + ".zip" : T("Archive") + ".zip")
        );
        await Task.Run(() =>
        {
            try
            {
                using var zip = ZipFile.Open(target, ZipArchiveMode.Create);
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in paths)
                {
                    // Do not overwrite files of the same name from different folders.
                    var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(p));
                    var root = name;
                    for (var n = 2; !used.Add(root); n++)
                        root = $"{Path.GetFileNameWithoutExtension(name)} ({n}){Path.GetExtension(name)}";
                    if (!Directory.Exists(p))
                    {
                        zip.CreateEntryFromFile(p, root);
                        continue;
                    }
                    zip.CreateEntry(root + "/");
                    foreach (var f in Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories))
                        zip.CreateEntryFromFile(f, root + "/" + Path.GetRelativePath(p, f).Replace('\\', '/'));
                }
            }
            catch
            {
                File.Delete(target);
                throw;
            }
        });
        return target;
    }
}
