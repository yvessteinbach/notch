using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Notch;

/// <summary>The widget grid: layout, picker, resizing and dragging.</summary>
internal sealed partial class SelfTest
{
    async Task Boards()
    {
        // Widgets
        Check(
            "Board: repairs broken settings",
            Widgets.Normalize(["claude", "claude", "nonsense", null!]).SequenceEqual(["claude", "", "", "", "", ""])
        );
        Check(
            "Board: centre and edge hit the right slot",
            NotchWindow.SlotAt(new(100, 100)) == 4 && NotchWindow.SlotAt(new(-20, 10)) == -1 && NotchWindow.SlotAt(new(230, 10)) == -1
        );
        _window.Open(Page.Home);
        _window.PlaceWidget("claude", new(2, 1, 1, 1));
        Check("Board: a swap survives a restart", Settings.Load().Widgets is ["", _, _, _, _, "claude"]);
        _window.PlaceWidget("claude", new(0, 0, 1, 1));
        _window.SetWidget(2, "");
        _window.SetWidget(3, "");
        _window.Open(Page.Picker);
        await _window.FillPicker();
        await Task.Delay(2500);
        var apps = (await AppEntry.AllAsync()).Count;
        if (apps == 0)
            _log.Add("     No apps on this system, board tested with widgets only");
        Check(
            "Picker: finds apps, no web links",
            _window.PickerList.Children.Count == apps && !AppEntry.IsApp("https://nodejs.org/", "Node.js website")
        );
        Check(
            "Picker: separates widgets and apps",
            _window.PickerWidgets.Children.Count == 4
                && _window.PickerWidgets.Children.All(x => Widgets.AppOf((string)x.Tag!) == null)
                && _window.PickerList.Children.All(x => Widgets.AppOf((string)x.Tag!) != null)
        );
        Shot("14-picker");
        _window.Search.Text = "battery";
        await _window.FillPicker();
        Check(
            "Picker: an empty group has no heading",
            _window.PickerWidgets.Children.Count + _window.PickerList.Children.Count > 0
                && (_window.PickerWidgetsHead.IsVisible) == (_window.PickerWidgets.Children.Count > 0)
                && (_window.PickerAppsHead.IsVisible) == (_window.PickerList.Children.Count > 0)
        );
        Shot("14b-picker-search");
        _window.Search.Text = "";
        await _window.FillPicker();
        _window.SetWidget(2, "focus");
        _window.SetWidget(3, "battery");
        var app = _window.PickerList.Children.Select(x => (string)x.Tag!).FirstOrDefault() ?? Widgets.AppId(new("x", "Sample"));
        _window.SetWidget(5, app);
        Check("Picker: an app ends up on the board", Settings.Load().Widgets[5] == app);
        await Task.Delay(500);
        _window.Open(Page.Home);
        Shot("15-board-full");
        _window.SetWidget(5, "");
    }

    /// <summary>Resizes through the API, without a pointer.</summary>
    Task Resizing()
    {
        _window.Open(Page.Home);
        string Now() =>
            string.Join(
                " ",
                _window
                    .WidgetGrid.Children.Where(x => AutomationProperties.GetName(x) != "Add widget")
                    .Select(x => $"{AutomationProperties.GetName(x)}:{Canvas.GetLeft(x)},{Canvas.GetTop(x)},{x.Width}x{x.Height}")
                    .Order()
            );
        _window.SetWidget(2, "");
        _window.SetWidget(3, "system");
        _window.SetWidget(4, "");
        var before = Now();
        _window.EditMode(true);
        _window.StartResize("system", new(0, 1, 1, 1), NotchWindow.Edges.Right | NotchWindow.Edges.Top, new(60, 76));
        _window.OnResizeMove(new(135, 74));
        Check(
            "Resize: snaps to two tiles without saving yet",
            Now().Contains("System load:0,72,136x64") && Settings.Load().WidgetSizes.Count == 0
        );
        _window.OnResizeMove(new(135, 10));
        Check(
            "Resize: 2x2 pushes the others aside",
            Now().Contains("System load:0,0,136x136") && Now().Contains(":144,0,64x64") && Now().Contains(":144,72,64x64")
        );
        Shot("19-resizing");
        _window.OnResizeMove(new(62, 76));
        Check("Resize: dragging back restores everything", Now() == before);
        _window.OnResizeMove(new(135, 10));
        _window.EndResize(false);
        Check("Resize: cancelling restores everything", Now() == before);
        _window.StartResize("system", new(0, 1, 1, 1), NotchWindow.Edges.Right, new(60, 100));
        _window.OnResizeMove(new(135, 100));
        _window.EndResize(true);
        Check("Resize: releasing saves", Settings.Load().WidgetSizes is { Count: 1 } z && z["system"] == "2x1");
        _window.PlaceWidget("system", new(0, 1, 1, 1));
        Shot("20-grips");
        Check("Editing: remove button and grip on every widget", Tools() == 6 && _window.EditDone.IsVisible);
        _window.Open(Page.Picker);
        _window.Open(Page.Home);
        Check("Editing: stays on after using the picker", Tools() == 6);
        _window.EditMode(false);
        HoverFirst();
        Shot("22-not-editing");
        Check("Editing: otherwise nothing shows, not even on hover", Tools() == 0 && _window.EditDone.IsVisible == false);
        _window.EditMode(true);
        _window.Collapse();
        _window.Open(Page.Home);
        Check("Editing: closing ends it", Tools() == 0);
        _window.EditMode(true);
        _window.SetWidget(4, "focus");
        _window.SetWidget(5, "battery");
        Shot("21-grips-bottom");
        _window.EditMode(false);
        _window.SetWidget(4, "");
        _window.SetWidget(5, "");
        return Task.CompletedTask;
    }

    /// <summary>The same with a real pointer, from press to release.</summary>
    Task Pointer()
    {
        _window.EditMode(false);
        foreach (var (slot, id) in new[] { (0, "claude"), (1, "date"), (2, ""), (3, "system"), (4, ""), (5, "") })
            _window.SetWidget(slot, id);
        _window.Open(Page.Home);
        Settle();
        Point At(double x, double y) => _window.WidgetGrid.TranslatePoint(new(x, y), _window)!.Value;
        void Drag(Point from, Point to)
        {
            _window.MouseMove(from);
            _window.MouseDown(from, MouseButton.Left);
            _window.MouseMove(from + (to - from) / 2, RawInputModifiers.LeftMouseButton);
            _window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            _window.MouseUp(to, MouseButton.Left);
            Settle();
        }
        Drag(At(32, 32), At(176, 104));
        Check("Pointer: drag a widget to a free slot", Settings.Load().Widgets is ["", "date", "", "system", "", "claude"]);
        _window.MouseDown(At(104, 32), MouseButton.Right);
        _window.MouseUp(At(104, 32), MouseButton.Right);
        Settle();
        Check("Pointer: right-click starts editing", Tools() == 6);
        Drag(At(62, 104), At(130, 104));
        Check("Pointer: dragging an edge resizes", Settings.Load().WidgetSizes.GetValueOrDefault("system") == "2x1");
        _window.EditMode(false);
        Click(At(32, 32));
        Check("Pointer: clicking the plus opens the picker", _window.PickerPage.IsVisible);
        _window.Open(Page.Home);
        Settle();
        Click(At(176, 104));
        Check("Pointer: clicking Claude opens the chat", _window.ChatPage.IsVisible && _window.Chat.Id == "claude");
        Click(_window.Gear.TranslatePoint(new(14, 14), _window)!.Value);
        Check("Pointer: the gear opens the settings", _window.SettingsPage.IsVisible);
        Click(_window.FocusTab.TranslatePoint(new(20, 14), _window)!.Value);
        Check("Pointer: a tab switches the page", _window.FocusPage.IsVisible);
        return Task.CompletedTask;
    }

    async Task Sizes()
    {
        var app = Widgets.AppId((await AppEntry.AllAsync()).FirstOrDefault() ?? new("x", "Sample"));
        // Sizes
        static string Map(Board b) =>
            string.Join(" ", b.Items.OrderBy(i => i.At.Slot).Select(i => $"{i.Id}:{i.At.Slot}:{i.At.W}x{i.At.H}"));
        var three = Board.Load(["claude", "date", "", "system", "", ""], null);
        Check(
            "Size: the neighbour moves to the free slot",
            Map(three.Place("claude", new(0, 0, 2, 1))!) == "claude:0:2x1 date:2:1x1 system:3:1x1"
        );
        Check(
            "Size: grows up and right from the bottom row",
            Map(three.Place("system", new(0, 0, 2, 2))!) is "system:0:2x2 claude:2:1x1 date:5:1x1" or "system:0:2x2 date:2:1x1 claude:5:1x1"
        );
        Check("Size: no room, no change", three.Place("system", new(0, 0, 3, 2)) == null && three.Place("date", new(2, 0, 2, 1)) == null);
        var wide = three.Place("claude", new(0, 0, 2, 1))!;
        Check(
            "Size: a large widget swaps with two small ones",
            Map(wide.Place("claude", new(0, 1, 2, 1))!) is var m2
                && m2.Contains("claude:3:2x1")
                && m2.Contains("date:2:1x1")
                && m2.Contains("system:0:1x1")
        );
        Check(
            "Size: nonsense in the settings becomes 1x1",
            Map(
                Board.Load(
                    ["claude", "date", "", "", "", "system"],
                    new Dictionary<string, string>
                    {
                        ["claude"] = "2x1",
                        ["date"] = "x",
                        ["system"] = "2x1",
                    }
                )
            ) == "claude:0:1x1 date:1:1x1 system:5:1x1"
        );
        Check(
            "Size: dragging snaps and stays on the board",
            NotchWindow.Pull(new(0, 1, 1, 1), false, true, true, false, new(60, -50)) == new Area(0, 0, 2, 2)
                && NotchWindow.Pull(new(1, 0, 2, 1), true, false, false, false, new(500, 0)) == new Area(2, 0, 1, 1)
                && NotchWindow.Pull(new(0, 0, 1, 1), false, true, false, true, new(30, 30)) == new Area(0, 0, 1, 1)
        );
        SampleLimits();
        var m = _window.Media;
        var cover = Picture.Cover();
        (m.HasMedia, m.IsPlaying, m.CanSeek, m.Title, m.Artist, m.Cover, m.Accent, m.Duration, m.Position) = (
            true,
            true,
            true,
            "A Song With a Rather Long Title",
            "Sample Band",
            cover,
            MediaService.AccentOf(cover),
            TimeSpan.FromSeconds(247),
            TimeSpan.FromSeconds(92)
        );
        int Pictures() => _window.WidgetGrid.GetVisualDescendants().OfType<Image>().Count(x => x.Source != null);
        _window.Open(Page.Home);
        Settle();
        foreach (var id in new[] { "claude", "chatgpt", "volume", "date", "focus", "battery", "system", app })
        foreach (var (wide2, high) in new[] { (2, 1), (3, 1), (1, 2), (2, 2), (3, 2) })
        {
            Only(id, wide2, high);
            if (id == app)
                await Until(() => Pictures() > 0);
            Shot($"size-{(id == app ? "app" : id)}-{wide2}x{high}");
        }
        Check(
            "Size: survives a restart",
            Settings.Load() is var again && Map(Board.Load(again.Widgets, again.WidgetSizes)) == app + ":0:3x2"
        );
    }

    /// <summary>Visible remove buttons and grips.</summary>
    int Tools() => _window.WidgetGrid.Children.OfType<Grid>().SelectMany(x => x.Children).Count(x => x is Button or Canvas && x.IsVisible);
}
