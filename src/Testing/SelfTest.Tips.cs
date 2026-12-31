using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;

namespace Notch;

/// <summary>Popup interaction and messages in the collapsed notch.</summary>
internal sealed partial class SelfTest
{
    async Task Tips()
    {
        SampleLimits();
        _window.Open(Page.Home);
        Settle();
        Point On(Control c) => c.TranslatePoint(new(c.Bounds.Width / 2, c.Bounds.Height / 2), _window)!.Value;
        _window.MouseMove(_window.WidgetGrid.TranslatePoint(new(32, 32), _window)!.Value);
        await Task.Delay(550);
        Settle();
        Check("Hover cards stay hidden", !_window.TipCard.IsVisible);
        var clock = Anim.Clock;
        var enabled = Anim.Enabled;
        try
        {
            var now = TimeSpan.Zero;
            Anim.Clock = () => now;
            Anim.Enabled = true;
            _window.Select(Page.Settings);
            void Step(int ms)
            {
                now += TimeSpan.FromMilliseconds(ms);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Settle();
            }
            Step(55);
            Check("Popup grows from the top", _window.FlyoutCard.Opacity is > 0 and < 1);
            _window.Select(Page.Home);
            Step(180);
            Check("Closing mid-animation cancels the reveal", !_window.FlyoutCard.IsVisible);
        }
        finally
        {
            Anim.Clock = clock;
            Anim.Enabled = enabled;
        }
        _window.CutoutForTest(new(185, 32));
        _window.OpenChat("claude");
        Shot("chat-popup");
        Check(
            "Chat below home",
            _window.HomePage.IsVisible
                && _window.Full.Height == 220
                && _window.FlyoutCard.Bounds.Top == 262
                && _window.FlyoutCard.Bounds.Bottom <= _window.Height
        );
        Check("Usage in chat", _window.UsageText.Text!.Contains("35%"));
        _window.OpenChat("chatgpt");
        Settle();
        Check("Switching providers updates the same popup", _window.FlyoutTitle.Text == "ChatGPT" && _window.Full.Height == 220);
        Click(On(_window.CloseCard));
        Check("Close keeps home open", !_window.FlyoutCard.IsVisible && _window.HomePage.IsVisible);
        Click(On(_window.Gear));
        Click(On(_window.LayoutSection));
        Shot("layout-settings");
        Check("Settings below home", _window.LayoutList.IsVisible && _window.FlyoutCard.Bounds.Top == 262);
        Click(On(_window.LayoutList.Children[1]));
        Check("Hidden tab saved", !_window.ShelfTab.IsVisible && Settings.Load().HiddenTabs.Contains("Shelf"));
        Click(On(_window.LayoutList.Children[0]));
        Check("Hiding the active tab selects another tab", _window.ClipboardPage.IsVisible && _window.SettingsPage.IsVisible);
        Click(On(_window.LayoutList.Children[2]));
        Check("Last tab stays available", !_window.LayoutList.Children[3].IsEnabled && _window.FocusPage.IsVisible);
        Click(On(_window.LayoutList.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Add widget")));
        Check("Settings opens the widget picker", _window.PickerPage.IsVisible && !_window.FlyoutCard.IsVisible);
    }

    async Task Notices()
    {
        string? Shown() => _window.LiveText.IsVisible ? _window.LiveText.Text : null;
        _window.Collapse();
        _window.Notify("a", "\uE73E", "First", 60);
        _window.Notify("b", "\uE73E", "Second", 60);
        _window.Notify("gone", "\uE73E", "No longer true", 60, () => false);
        _window.Notify("c", "\uE73E", "Third", 60);
        _window.Notify("b", "\uE73E", "Second again", 60);
        Check("Messages: the first stays until it is over", Shown() == "First");
        _window.EndToastForTest();
        Check("Messages: skips what is no longer true", Shown() == "Third");
        _window.Open(Page.Shelf);
        _window.EndToastForTest();
        _window.Collapse();
        Check("Messages: wait while Notch is open, the newest per session counts", Shown() == "Second again");
        _window.EndToastForTest();
        Check("Messages: then nothing is left", Shown() == null);

        // Without a widget for ChatGPT, its sessions are still watched.
        var chat = _window.Chats[1];
        for (var i = 0; i < 6; i++)
            _window.SetWidget(i, "");
        chat.Runs = [new("made up", "", RunState.Busy)];
        _window.SampleAgents();
        await Until(() => chat.Runs.All(r => r.Id != "made up"));
        Check("Messages: sessions count without a widget", chat.Runs.All(r => r.Id != "made up"));
    }
}
