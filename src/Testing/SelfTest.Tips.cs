using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;

namespace Notch;

/// <summary>The card next to the pointer, and the messages in the collapsed notch.</summary>
internal sealed partial class SelfTest
{
    async Task Tips()
    {
        var card = _window.TipCard;
        string Text() =>
            string.Join(" ", card.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
        Rect At() => new(Canvas.GetLeft(card), Canvas.GetTop(card), card.DesiredSize.Width, card.DesiredSize.Height);
        async Task Rest(Point p)
        {
            _window.MouseMove(p);
            await Task.Delay(550);
            Settle();
        }
        Point On(Control c) => c.TranslatePoint(new(c.Bounds.Width / 2, c.Bounds.Height / 2), _window)!.Value;
        Point Slot(int x, int y) => _window.WidgetGrid.TranslatePoint(new(32 + x * 72, 32 + y * 72), _window)!.Value;

        var app = Widgets.AppId(new("x", "Sample App"));
        foreach (var (slot, id) in new[] { (0, "claude"), (1, "date"), (2, ""), (3, "chatgpt"), (4, app), (5, "system") })
            _window.SetWidget(slot, id);
        SampleLimits();
        _window.Open(Page.Home);
        Shot("tip-none");

        _window.MouseMove(Slot(0, 0));
        Check("Tip: passing by shows nothing", !card.IsVisible);
        await Rest(Slot(0, 0) + new Vector(2, 0));
        Shot("tip-claude");
        Check(
            "Tip: limits and running sessions",
            card.IsVisible && Text() is var t && t.Contains("35%") && t.Contains("Website") && !t.Contains("Old")
        );
        Check(
            "Tip: hangs below the notch and covers nothing",
            At().Y >= _window.Full.Bounds.Height && At().Bottom <= _window.Height && At().X >= 0 && At().Right <= _window.Width
        );
        Check("Tip: centred on its widget", Math.Abs(At().Center.X - Slot(0, 0).X) <= 1);
        _window.MouseMove(Slot(0, 1));
        Settle();
        Shot("tip-chatgpt");
        Check("Tip: the next widget follows at once", card.IsVisible && Text().StartsWith("ChatGPT"));
        _window.Chats[1].Limits = null;
        _window.Chats[1].Runs =
        [
            .. Enumerable.Range(1, 6).Select(i => new AgentRun($"{i}", $"Session with a rather long name {i}", RunState.Busy)),
        ];
        await Rest(Slot(1, 0));
        Check("Tip: nothing for a widget that says it all", !card.IsVisible);
        await Rest(Slot(0, 1));
        Shot("tip-unknown");
        Check("Tip: says why there are no limits, and counts the rest", Text().Contains("2 more") && At().Bottom <= _window.Height);
        await Rest(Slot(1, 1));
        Shot("tip-app");
        Check("Tip: name of an app", card.IsVisible && Text() == "Sample App" && Math.Abs(At().Center.X - Slot(1, 1).X) <= 1);
        _window.Select(Page.Shelf);
        Settle();
        Check("Tip: gone with its page", !card.IsVisible);

        Directory.CreateDirectory(_data);
        var file = Path.Combine(_data, "Quote.txt");
        File.WriteAllText(file, "one");
        _window.AddFiles([file]);
        Settle();
        await Rest(_window.ShelfList.TranslatePoint(new(50, 60), _window)!.Value);
        Shot("tip-shelf");
        Check("Tip: where a file is", card.IsVisible && Text() == file && At().Y >= _window.Full.Bounds.Height);

        _window.Open(Page.Chat);
        Settle();
        await Rest(On(_window.ChatFolder));
        Shot("tip-chat");
        Check("Tip: fits below the tallest page", card.IsVisible && At().Bottom <= _window.Height);
        _window.CutoutForTest(new(185, 32));
        await Rest(On(_window.ChatNew));
        await Rest(On(_window.ChatFolder));
        Check("Tip: and on a MacBook", card.IsVisible && At().Bottom <= _window.Height);
        _window.CutoutForTest(default);

        _window.SetLanguage("de");
        SampleLimits();
        _window.Open(Page.Home);
        Settle();
        await Rest(Slot(0, 0));
        Shot("de-tip-claude");
        Check(
            "Tip: nothing is left untranslated" + string.Concat(Lang.Missing.Select(x => $"\n     missing: {x}")),
            card.IsVisible && Lang.Missing.Count == 0
        );
        _window.EditMode(true);
        Settle();
        Check("Tip: not while editing", !card.IsVisible);
        _window.EditMode(false);
        _window.Collapse();
        _window.SetLanguage("en");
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
