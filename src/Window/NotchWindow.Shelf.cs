using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;

namespace Notch;

/// <summary>The file shelf: dropping in, dragging out and packing.</summary>
internal sealed partial class NotchWindow
{
    void OnDrag(object? s, DragEventArgs e)
    {
        var ok = !_ownDrag && e.DataTransfer.Contains(DataFormat.File);
        // Only offer Copy: with Move, Explorer would delete the original.
        e.DragEffects =
            ok && e.DragEffects.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy
            : ok && e.DragEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link
            : DragDropEffects.None;
        e.Handled = true;
        if (!ok)
            return;
        if (!_open || _page != Page.Shelf)
            Open(Page.Shelf);
        DropFrame.Stroke = Res("Brand");
    }

    void OnDrop(object? s, DragEventArgs e)
    {
        OnDrag(s, e);
        if (e.DragEffects != DragDropEffects.None && e.DataTransfer.TryGetFiles() is { } files)
            AddFiles(files.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray());
    }

    internal void AddFiles(string[] files)
    {
        Shelf.Add(files);
        Dispatcher.UIThread.Post(() => ShelfScroll.Offset = new(ShelfScroll.Extent.Width, 0), DispatcherPriority.Loaded);
    }

    static T Of<T>(object? s) => (T)((Control)s!).DataContext!;

    void OnTileDown(object? s, PointerPressedEventArgs e)
    {
        if (!e.Properties.IsLeftButtonPressed)
            return;
        (_pressed, _press, _dragStart) = (Of<ShelfItem>(s), e, e.GetPosition(this));
        if (e.ClickCount != 2)
            return;
        _pressed = null;
        Os.Open(Of<ShelfItem>(s).FullPath);
    }

    async void OnTileMove(object? s, PointerEventArgs e)
    {
        if (_pressed == null || _press == null || !e.Properties.IsLeftButtonPressed)
            return;
        var d = e.GetPosition(this) - _dragStart;
        if (Math.Abs(d.X) < 5 && Math.Abs(d.Y) < 5)
            return;
        var (item, press) = (_pressed, _press);
        (_pressed, _press) = (null, null);
        var files = (item.Selected ? Shelf.Items.Where(i => i.Selected) : [item]).Where(i => i.Exists).Select(i => i.FullPath).ToArray();
        if (files.Length == 0)
        {
            Shelf.RemoveMissing();
            return;
        }
        _ownDrag = true;
        try
        {
            var data = new DataTransfer();
            await ClipItem.AddFiles(data, StorageProvider, files);
            await DragDrop.DoDragDropAsync(press, data, DragDropEffects.Copy);
        }
        catch (Exception x)
        {
            Log.Write("Dragging a file out", x);
        }
        finally
        {
            _ownDrag = false;
        }
    }

    void OnTileUp(object? s, PointerReleasedEventArgs e)
    {
        if (_pressed == null)
            return;
        _pressed.Selected = !_pressed.Selected;
        _pressed = null;
        RefreshShelf();
    }

    void OnTileRemove(object? s, RoutedEventArgs e) => Shelf.Items.Remove(Of<ShelfItem>(s));

    void OnShelfClear(object? s, RoutedEventArgs e) => Shelf.Items.Clear();

    void OnShelfWheel(object? s, PointerWheelEventArgs e)
    {
        ShelfScroll.Offset = new(ShelfScroll.Offset.X - (e.Delta.Y + e.Delta.X) * 120, 0);
        e.Handled = true;
    }

    async void OnShelfCopy(object? s, RoutedEventArgs e)
    {
        Shelf.RemoveMissing();
        var files = Shelf.Targets().Select(i => i.FullPath).ToArray();
        if (files.Length > 0)
            ShelfInfo.Text = await Copy(new ClipItem { Files = files }) ? T("Copied") : T("The clipboard is busy right now");
    }

    async Task<bool> Copy(ClipItem item) =>
        Clipboard is { } c && await ClipboardHistory.CopyAsync(c, await item.ToDataAsync(StorageProvider));

    async void OnZip(object? s, RoutedEventArgs e) => await ZipSelection();

    internal async Task ZipSelection()
    {
        Shelf.RemoveMissing();
        var files = Shelf.Targets().Select(i => i.FullPath).ToArray();
        if (files.Length == 0)
            return;
        ZipButton.IsEnabled = false;
        ShelfInfo.Text = T("Creating ZIP …");
        try
        {
            AddFiles([await Shelf.ZipAsync(files)]);
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            Log.Write("ZIP", x);
            ShelfInfo.Text = T("Could not create the ZIP. Is a file still open?");
        }
        finally
        {
            ZipButton.IsEnabled = true;
        }
    }
}
