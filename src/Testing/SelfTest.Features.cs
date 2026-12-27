using System.IO.Compression;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media.Imaging;

namespace Notch;

/// <summary>Shelf, clipboard, focus timer and music.</summary>
internal sealed partial class SelfTest
{
    async Task Shelves()
    {
        Directory.CreateDirectory(Path.Combine(_data, "Photos", "empty"));
        Directory.CreateDirectory(Path.Combine(_data, "b"));
        var a = Path.Combine(_data, "Quote.txt");
        File.WriteAllText(a, "one");
        var a2 = Path.Combine(_data, "b", "Quote.txt");
        File.WriteAllText(a2, "two");
        File.WriteAllText(Path.Combine(_data, "Photos", "x.txt"), "three");
        var pic = Path.Combine(_data, "Wallpaper.png");
        var cover = Picture.Cover();
        cover.Save(pic, new PngBitmapEncoderOptions());
        Shot("01-idle");
        var (mk, accent) = (_window.Media, _window.Media.Accent);
        (mk.HasMedia, mk.IsPlaying, mk.Cover, mk.Accent) = (true, true, cover, MediaService.AccentOf(cover));
        for (var i = 0; i < 12; i++)
            _window.WaveForTest.Push(0.6);
        Shot("01b-music-collapsed");
        (mk.HasMedia, mk.IsPlaying, mk.Cover, mk.Accent) = (false, false, null, accent);
        // Drag in, as from Explorer
        _window.Open(Page.Home);
        Settle();
        var drop = new DataTransfer();
        await ClipItem.AddFiles(drop, _window.StorageProvider, [a]);
        foreach (var step in new[] { RawDragEventType.DragEnter, RawDragEventType.DragOver, RawDragEventType.Drop })
            _window.DragDrop(new(_window.Width / 2, 100), step, drop, DragDropEffects.Copy);
        Settle();
        Check(
            "Shelf: dropping a file adds it",
            _window.Shelf.Items.Count == 1 && _window.Shelf.Items[0].FullPath == a && _window.ShelfPage.IsVisible
        );
        _window.Shelf.Items.Clear();
        _window.Open(Page.Home);
        Shot("02-home-empty");
        _window.Open(Page.Shelf);
        Shot("03-shelf-empty");
        _window.AddFiles([a, a2, Path.Combine(_data, "Photos"), pic, a, Path.Combine(_data, "missing")]);
        Check("Shelf: ignores duplicates and missing files", _window.Shelf.Items.Count == 4);
        Settle();
        Check(
            "Shelf: list and footer are visible",
            _window.ShelfScroll.IsVisible && _window.ShelfActions.IsVisible && !_window.ShelfEmpty.IsVisible
        );
        await Until(() => _window.Shelf.Items.All(HasPicture));
        Check("Shelf: thumbnails loaded", _window.Shelf.Items.All(HasPicture));
        await _window.ZipSelection();
        var zipPath = Path.Combine(_data, "Archive.zip");
        using (var zip = ZipFile.OpenRead(zipPath))
        {
            var names = zip.Entries.Select(x => x.FullName).ToHashSet();
            Check(
                "ZIP: contains folders and files of the same name",
                names.IsSupersetOf(["Quote.txt", "Quote (2).txt", "Photos/x.txt", "Wallpaper.png"])
            );
        }
        Check("ZIP: ends up on the shelf", _window.Shelf.Items.Any(i => i.FullPath == zipPath));
        Check("ZIP: never overwrites", Shelf.Unique(zipPath).EndsWith("Archive (2).zip"));
        Check("Shelf: survives a restart", new Shelf(Settings.Load()).Items.Count == 5);
        _window.Shelf.Items[1].Selected = true;
        await Until(() => _window.Shelf.Items.All(HasPicture));
        Check("ZIP: icon loaded", _window.Shelf.Items.All(HasPicture));
        Shot("04-shelf");
        _window.Shelf.Items.Clear();
        Check("Clear: originals are kept", File.Exists(a) && File.Exists(a2) && File.Exists(pic));
    }

    /// <summary>Works on the history directly, the real clipboard is not touched.</summary>
    async Task Clipboard()
    {
        Directory.CreateDirectory(_data);
        var cover = Picture.Cover();
        string a = Path.Combine(_data, "Quote.txt"),
            pic = Path.Combine(_data, "Wallpaper.png");
        File.WriteAllText(a, "one");
        cover.Save(pic, new PngBitmapEncoderOptions());
        _window.Open(Page.Clipboard);
        Shot("05-clipboard-empty");
        foreach (
            var t in new[]
            {
                "dotnet publish -c Release",
                "https://avaloniaui.net/",
                "Hello,\r\n\r\nthank you for your enquiry. I will send you the quote by Friday, so you can discuss it with your team.",
                "#FFB340",
            }
        )
            _window.Clips.Add(new() { Text = t });
        _window.Clips.Add(new() { Image = cover });
        _window.Clips.Add(new() { Files = [a, pic] });
        _window.Clips.Add(new() { Text = "#FFB340" });
        Check("Clipboard: duplicates move to the top", _window.Clips.Items.Count == 6 && _window.Clips.Items[0].Text == "#FFB340");
        Shot("06-clipboard");
        for (var i = 0; i < 80; i++)
            _window.Clips.Add(new() { Text = "n" + i });
        Check("Clipboard: limited to 50", _window.Clips.Items.Count == 50);
        static DataTransfer Copied(string? mark, byte[]? value = null)
        {
            var item = DataTransferItem.CreateText("x");
            if (mark != null)
                item.Set(DataFormat.CreateBytesPlatformFormat(mark), value ?? new byte[4]);
            var d = new DataTransfer();
            d.Add(item);
            return d;
        }
        if (Platform.Current.PrivateFormats is [var mark, ..])
            Check(
                "Clipboard: skips password managers",
                await ClipboardHistory.IsPrivate(Copied(mark))
                    && await ClipboardHistory.IsPrivate(Copied("CanIncludeInClipboardHistory"))
                    && !await ClipboardHistory.IsPrivate(Copied(null))
            );
    }

    async Task Focus()
    {
        _window.Open(Page.Focus);
        Shot("07-focus");
        _window.Timer.Set(TimeSpan.FromMinutes(25));
        _window.Timer.Toggle();
        await Task.Delay(1300);
        _window.Timer.Toggle();
        var left = _window.Timer.Left;
        await Task.Delay(400);
        Check("Timer: runs and stops on pause", left < TimeSpan.FromSeconds(1499) && _window.Timer.Left == left);
        Shot("08-focus-paused");
        _window.Collapse();
        Shot("09-timer-collapsed");
        var done = false;
        _window.Timer.Finished += () => done = true;
        _window.Timer.Set(TimeSpan.FromMilliseconds(300));
        _window.Timer.Toggle();
        await Task.Delay(1000);
        Check("Timer: reports the end", done && !_window.Timer.Running);
        Shot("10-time-up");
        _window.Timer.Set(TimeSpan.FromMinutes(25));
    }

    Task Music()
    {
        var cover = Picture.Cover();
        // Music with sample data
        var m = _window.Media;
        m.HasMedia = m.IsPlaying = m.CanSeek = true;
        m.Title = "A Song With a Rather Long Title";
        m.Artist = "Sample Band";
        m.Cover = cover;
        m.Accent = MediaService.AccentOf(cover);
        m.Duration = TimeSpan.FromSeconds(247);
        m.Position = TimeSpan.FromSeconds(92);
        _window.Open(Page.Home);
        Shot("11-home-music");
        _window.ToastForTest("A Song With a Title  ·  Sample Band");
        _window.Collapse();
        for (var i = 0; i < 12; i++)
            _window.WaveForTest.Push(0.6);
        Shot("12-track-change");
        _window.HintForTest(true);
        Shot("13-drop-hint");
        _window.HintForTest(false);

        // Waveform
        double Wave(double peak)
        {
            var x = new Waveform();
            for (var i = 0; i < 30; i++)
                x.Push(peak);
            return x.Highest;
        }
        Check(
            "Waveform: moves with quiet music, but not with silence",
            Wave(0.02) > 0.6 && Wave(0.9) > 0.6 && Wave(0) == 0 && Wave(1e-9) < 0.01
        );
        return Task.CompletedTask;
    }
}
