using Avalonia.Headless;
using Avalonia.Threading;

namespace Notch;

/// <summary>
/// <c>Notch --screenshots FOLDER pages</c> renders the pictures for the README with sample data,
/// <c>demo</c> the frames that <c>scripts/make-demo.py</c> turns into an animation.
/// </summary>
internal sealed class Screenshots
{
    const int FramesPerSecond = 30;

    readonly string _folder;
    readonly string _data;
    readonly NotchWindow _window;
    TimeSpan _now;
    int _frame;

    Screenshots(string folder, bool demo)
    {
        _folder = folder;
        _data = Path.Combine(folder, demo ? "data-demo" : "data");
        Settings.Folder = Path.Combine(folder, demo ? "state-demo" : "state");
        foreach (var old in new[] { _data, Settings.Folder })
            if (Directory.Exists(old))
                Directory.Delete(old, true);
        Directory.CreateDirectory(Path.Combine(folder, "frames"));
        Directory.CreateDirectory(Path.Combine(_data, "website"));
        // Set before the window exists, otherwise its first frame mixes two clocks.
        Anim.Enabled = demo;
        if (demo)
            Anim.Clock = () => _now;
        new Settings { Language = "en", ClaudeFolder = Path.Combine(_data, "website") }.Save();
        _window = new NotchWindow(Settings.Load());
        _window.Show();
    }

    public static async void Run(string folder, bool demo)
    {
        SelfTest.Running = true;
        var shots = new Screenshots(Path.GetFullPath(folder), demo);
        var failed = 0;
        try
        {
            await shots.FillWithSamples();
            if (demo)
                shots.Demo();
            else
                shots.Pages();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            failed = 1;
        }
        shots._window.Close();
        SelfTest.End(failed);
    }

    async Task FillWithSamples()
    {
        var cover = Picture.Cover();
        var media = _window.Media;
        media.HasMedia = media.IsPlaying = media.CanSeek = true;
        (media.Title, media.Artist) = ("Late Night Drive", "Sample Band");
        (media.Cover, media.Accent) = (cover, MediaService.AccentOf(cover));
        (media.Duration, media.Position) = (TimeSpan.FromSeconds(247), TimeSpan.FromSeconds(113));

        var soon = DateTimeOffset.Now.AddHours(2);
        _window.Chats[0].Limits = new(new(0.35, soon), new(0.58, soon.AddDays(2)));
        _window.Chats[0].Runs = [new("1", "Website", RunState.Busy)];
        _window.Chats[1].Limits = new(new(0.8, soon), new(0.4, soon.AddDays(3)));
        _window.Chats[1].Runs = [new("1", "Quote", RunState.Waiting)];
        Board(
            ("claude", new(0, 0, 1, 1)),
            ("chatgpt", new(1, 0, 1, 1)),
            ("date", new(2, 0, 1, 1)),
            ("focus", new(0, 1, 1, 1)),
            ("system", new(1, 1, 2, 1))
        );

        string[] files = ["Invoice.txt", "Notes.txt", "Wallpaper.png"];
        foreach (var name in files[..2])
            File.WriteAllText(Path.Combine(_data, name), "Sample");
        cover.Save(Path.Combine(_data, files[2]), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        _window.AddFiles([.. files.Select(name => Path.Combine(_data, name)), Path.Combine(_data, "website")]);
        for (var i = 0; i < 50 && _window.Shelf.Items.Any(item => item.Icon == null); i++)
            await Task.Delay(100);

        foreach (var text in new[] { "dotnet publish -c Release", "https://avaloniaui.net/", "#FFB340" })
            _window.Clips.Add(new() { Text = text });
        _window.Clips.Add(new() { Image = cover });
        _window.Clips.Add(new() { Text = "Thank you for your enquiry. I will send you the quote by Friday." });

        var chat = _window.Chat;
        chat.Messages.Add(new(ChatRole.User, "Which process is using port 3000?"));
        chat.Messages.Add(
            new(
                ChatRole.Agent,
                "On macOS and Linux, `lsof` tells you:\n\n```sh\nlsof -i :3000\n```\n\n- The **PID** column is the process id\n- End it with `kill PID`"
            )
        );
    }

    void Board(params (string Id, Area At)[] widgets)
    {
        for (var slot = 0; slot < Notch.Board.Slots; slot++)
            _window.SetWidget(slot, "");
        foreach (var (id, at) in widgets)
        {
            _window.SetWidget(at.Slot, id);
            _window.PlaceWidget(id, at);
        }
    }

    // ---------- Pages ----------

    void Pages()
    {
        Shot("home", Page.Home, 250);
        Shot("shelf", Page.Shelf, 274);
        Shot("clipboard", Page.Clipboard, 366);
        Shot("chat", Page.Chat, 470);
        _window.Timer.Toggle();
        Shot("focus", Page.Focus, 236);
        _window.Timer.Reset();
        Shot("settings", Page.Settings, 422);
        Board(("claude", new(0, 0, 2, 1)), ("chatgpt", new(0, 1, 2, 1)), ("date", new(2, 0, 1, 2)));
        Shot("widgets-agents", Page.Home, 250);
        Board(("date", new(0, 0, 2, 2)), ("focus", new(2, 0, 1, 1)), ("claude", new(2, 1, 1, 1)));
        _window.EditMode(true);
        Shot("widgets-edit", Page.Home, 250);
    }

    void Shot(string name, Page page, double height)
    {
        _window.Open(page);
        for (var pass = 0; pass < 2; pass++)
        {
            _window.Refresh();
            _window.SettleForTest();
            Dispatcher.UIThread.RunJobs();
            _window.UpdateLayout();
        }
        Picture.Save(_window, new(_window.Width, height), Path.Combine(_folder, name + ".png"));
    }

    // ---------- Demo ----------

    /// <summary>A short tour. Time only passes from frame to frame, so the result is smooth on any machine.</summary>
    void Demo()
    {
        Record(1.2);
        _window.Open(Page.Home);
        Record(2.2);
        _window.Select(Page.Shelf);
        Record(1.6);
        _window.Select(Page.Clipboard);
        Record(1.6);
        _window.OpenChat("claude");
        Record(2.4);
        _window.Collapse();
        Record(0.9);
        foreach (var percent in new[] { 48, 52, 56, 60, 64 })
        {
            _window.ShowHud(NotchWindow.VolumeHud(percent, false));
            Record(0.14);
        }
        Record(1);
        _window.EndHudForTest();
        Record(0.8);
    }

    void Record(double seconds)
    {
        for (var i = 0; i < seconds * FramesPerSecond; i++)
        {
            _now += TimeSpan.FromSeconds(1.0 / FramesPerSecond);
            _window.WaveForTest.Push(0.6 + 0.25 * Math.Sin(_frame * 0.21) + 0.15 * Math.Sin(_frame * 0.57));
            _window.Refresh();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            Picture.Save(_window, new(_window.Width, 470), Path.Combine(_folder, "frames", $"{_frame++:0000}.png"));
        }
    }
}
