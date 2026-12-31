using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace Notch;

/// <summary>The page for picking a widget or app.</summary>
internal sealed partial class NotchWindow
{
    void OnSearch(object? s, TextChangedEventArgs e)
    {
        SearchHint.IsVisible = string.IsNullOrEmpty(Search.Text);
        _ = FillPicker();
    }

    void OnSearchKey(object? s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Select(Page.Home);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && PickerWidgets.Children.Concat(PickerList.Children).FirstOrDefault() is { } first)
        {
            Pick((string)first.Tag!);
            e.Handled = true;
        }
    }

    internal async Task FillPicker()
    {
        var run = ++_pickerRun;
        var query = (Search.Text ?? "").Trim();
        PickerScroll.ScrollToHome();
        // Built-in widgets are there immediately, apps follow.
        var widgets = FillGroup(PickerWidgetsHead, PickerWidgets, Notch.Widgets.BuiltIn.Select(b => b.Id), query);
        // Only one query at a time: two at once get in each other's way in the shell.
        _apps ??= AppEntry.AllAsync();
        if (!_apps.IsCompleted)
        {
            FillGroup(PickerAppsHead, PickerList, [], query);
            PickerInfo.Text = T("Loading apps …");
            PickerInfo.IsVisible = true;
        }
        var apps = await _apps;
        if (run != _pickerRun)
            return;
        var found = widgets + FillGroup(PickerAppsHead, PickerList, apps.Select(Notch.Widgets.AppId), query);
        PickerInfo.Text = T("Nothing found");
        PickerInfo.IsVisible = found == 0;
    }

    /// <summary>Fills one group of the picker. Without matches its heading disappears too.</summary>
    int FillGroup(TextBlock head, WrapPanel panel, IEnumerable<string> all, string query)
    {
        panel.Children.Clear();
        var faces = new Dictionary<string, Action>();
        foreach (
            var id in all.Where(id =>
                !_settings.Widgets.Contains(id) && Notch.Widgets.NameOf(id).Contains(query, StringComparison.CurrentCultureIgnoreCase)
            )
        )
            panel.Children.Add(PickerTile(id, faces));
        foreach (var update in faces.Values)
            update();
        head.IsVisible = panel.IsVisible = panel.Children.Count > 0;
        return panel.Children.Count;
    }

    Control PickerTile(string id, Dictionary<string, Action> faces)
    {
        var name = Notch.Widgets.NameOf(id);
        var back = new Border { CornerRadius = new(16), Background = Res("Raised") };
        var label = Text(11, FontWeight.Normal, "Muted");
        label.Text = name;
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.Margin = new(0, 6, 0, 0);
        var tile = new StackPanel
        {
            Tag = id,
            Width = 76,
            Margin = new(0, 0, 8, 12),
            Background = Brushes.Transparent,
            Cursor = Hand,
            Children =
            {
                new Grid
                {
                    Width = TileSize,
                    Height = TileSize,
                    Children = { back, Face(id, faces, 1, 1) },
                },
                label,
            },
        };
        // Only if there was no room for the whole name.
        Tip.SetContent(tile, () => label.TextLayout.TextLines.Any(l => l.HasCollapsed) ? name : null);
        tile.PointerEntered += (_, _) =>
        {
            back.Background = Res("Hover");
            label.Foreground = Res("Ink");
        };
        tile.PointerExited += (_, _) =>
        {
            back.Background = Res("Raised");
            label.Foreground = Res("Muted");
        };
        tile.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Left && Over(tile, e))
                Pick(id);
        };
        return tile;
    }

    internal void Pick(string id)
    {
        SetWidget(_slot, id);
        Select(Page.Home);
    }
}
