using System.Collections.ObjectModel;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace Notch;

public sealed class ClipItem
{
    public string? Text { get; init; }
    public Bitmap? Image { get; init; }
    public string[]? Files { get; init; }
    public DateTime At { get; init; } = DateTime.Now;

    public bool IsImage => Image != null;
    public bool ShowGlyph => Image == null;
    public string Time => At.ToString("HH:mm");
    public string Glyph =>
        Files != null ? "\uE8B7"
        : IsLink ? "\uE71B"
        : "\uE8A5";
    bool IsLink => Text != null && Uri.TryCreate(Text.Trim(), UriKind.Absolute, out var u) && u.Scheme is "http" or "https";
    public string Preview =>
        Files != null ? string.Join(", ", Files.Select(Path.GetFileName))
        : Image != null ? T("Image · {0} × {1}", Image.PixelSize.Width, Image.PixelSize.Height)
        : string.Join(' ', Text![..Math.Min(Text!.Length, 400)].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public bool SameAs(ClipItem o) =>
        Text != null ? Text == o.Text
        : Files != null ? o.Files != null && Files.SequenceEqual(o.Files)
        : Image != null
            && o.Image != null
            && Image.PixelSize == o.Image.PixelSize
            && Pixels.Of(Image).AsSpan().SequenceEqual(Pixels.Of(o.Image));

    public async Task<DataTransfer> ToDataAsync(IStorageProvider storage)
    {
        var d = new DataTransfer();
        if (Text != null)
            d.Add(DataTransferItem.CreateText(Text));
        if (Image != null)
            d.Add(DataTransferItem.Create(DataFormat.Bitmap, Image));
        if (Files != null)
            await AddFiles(d, storage, Files);
        return d;
    }

    public static async Task AddFiles(DataTransfer d, IStorageProvider storage, IEnumerable<string> files)
    {
        foreach (var f in files)
        {
            IStorageItem? item = Directory.Exists(f)
                ? await storage.TryGetFolderFromPathAsync(f)
                : await storage.TryGetFileFromPathAsync(f);
            if (item != null)
                d.Add(DataTransferItem.CreateFile(item));
        }
    }
}

/// <summary>History in memory only, nothing is written to disk.</summary>
public sealed class ClipboardHistory(Settings settings)
{
    const int MaxItems = 50,
        MaxImages = 10;
    public ObservableCollection<ClipItem> Items { get; } = [];

    public async Task CaptureAsync(IClipboard clipboard)
    {
        if (!settings.RecordClipboard)
            return;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            await Task.Delay(60 + attempt * 80);
            try
            {
                using var data = await clipboard.TryGetDataAsync();
                if (data != null && !await IsPrivate(data) && await Read(data) is { } item)
                    Add(item);
                return;
            }
            // Another app has the clipboard open right now: try again.
            catch (Exception e) when (e is System.Runtime.InteropServices.ExternalException or TimeoutException) { }
            catch (Exception e)
            {
                Log.Write("Reading the clipboard", e);
                return;
            }
        }
    }

    internal static async Task<bool> IsPrivate(IAsyncDataTransfer d)
    {
        if (d.Formats.Any(f => Platform.Current.PrivateFormats.Contains(f.Identifier)))
            return true;
        const string history = "CanIncludeInClipboardHistory";
        return d.Formats.Any(f => f.Identifier == history)
            && await d.TryGetValueAsync(DataFormat.CreateBytesPlatformFormat(history)) is { Length: >= 4 } m
            && m[0] == 0;
    }

    static async Task<ClipItem?> Read(IAsyncDataTransfer d)
    {
        if (
            d.Contains(DataFormat.File)
            && await d.TryGetFilesAsync() is { Length: > 0 } files
            && files.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray() is { Length: > 0 } paths
        )
            return new() { Files = paths };
        if (d.Contains(DataFormat.Text) && await d.TryGetTextAsync() is { } t && !string.IsNullOrWhiteSpace(t))
            return new() { Text = t };
        // Screenshots often have a broken alpha channel, so store them without transparency.
        if (d.Contains(DataFormat.Bitmap) && await d.TryGetBitmapAsync() is { } img)
            using (img)
                return new() { Image = Pixels.Solid(img) };
        return null;
    }

    public void Add(ClipItem item)
    {
        if (Items.FirstOrDefault(item.SameAs) is { } old)
            Items.Remove(old);
        Items.Insert(0, item);
        foreach (var i in Items.Where(i => i.Image != null).Skip(MaxImages).ToList())
            Items.Remove(i);
        while (Items.Count > MaxItems)
            Items.RemoveAt(Items.Count - 1);
    }

    public static async Task<bool> CopyAsync(IClipboard clipboard, DataTransfer data)
    {
        for (var i = 0; i < 5; i++)
        {
            try
            {
                await clipboard.SetDataAsync(data);
                // So the content is still there after Notch quits.
                await clipboard.FlushAsync();
                return true;
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.ExternalException or TimeoutException)
            {
                await Task.Delay(60);
            }
        }
        return false;
    }
}
