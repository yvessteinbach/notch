using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Notch;

/// <summary>
/// <c>Notch --selftest FOLDER</c> checks the logic and renders every state as PNG, without a display.
/// <c>--only NAME</c> runs a single part. Parts have their own folders and may run at the same time.
/// </summary>
internal sealed partial class SelfTest
{
    public static bool Running { get; internal set; }

    readonly string _folder,
        _data;
    readonly List<string> _log = [];
    readonly NotchWindow _window;
    int _failed;

    SelfTest(string folder, string part)
    {
        _folder = folder;
        _data = Path.Combine(folder, "data-" + part);
        Settings.Folder = Path.Combine(folder, "state-" + part);
        foreach (var old in new[] { _data, Settings.Folder })
            if (Directory.Exists(old))
                Directory.Delete(old, true);
        new Settings { Language = "en" }.Save();
        _window = new NotchWindow(Settings.Load());
        _window.Show();
    }

    public static async void Run(string folder, string[] options)
    {
        Running = true;
        folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(folder);
        if (options.Contains("--drawn-icons"))
            Icons.Drawn = true;
        var parts = new (string Name, Func<SelfTest, Task> Run)[]
        {
            ("shelf", t => t.Shelves()),
            ("clipboard", t => t.Clipboard()),
            ("focus", t => t.Focus()),
            ("music", t => t.Music()),
            ("board", t => t.Boards()),
            ("resize", t => t.Resizing()),
            ("pointer", t => t.Pointer()),
            ("sizes", t => t.Sizes()),
            ("limits", t => t.AgentLimits()),
            ("chat", t => t.Chat()),
            ("hud", t => t.Huds()),
            ("battery", t => t.BatteryIcons()),
            ("language", t => t.Languages()),
            ("camera", t => t.Camera()),
            ("updates", t => t.Updating()),
            ("tips", t => t.Tips()),
            ("notices", t => t.Notices()),
            ("unix", t => t.Unix()),
            ("clis", t => t.Clis()),
            ("release", t => t.ReleasePackage()),
            ("claude", t => t.Live("claude")),
            ("chatgpt", t => t.Live("chatgpt")),
        };
        var chosen = Array.IndexOf(options, "--only") is >= 0 and var i && i + 1 < options.Length ? options[i + 1].Split(',') : null;
        // Real conversations use up the allowance, so they only run on request.
        var run = parts
            .Where(p => chosen?.Contains(p.Name) ?? (p.Name is not ("claude" or "chatgpt" or "release") || options.Contains("--" + p.Name)))
            .ToArray();
        var log = new List<string>();
        var failed = run.Length == 0 ? 1 : 0;
        var result = Path.Combine(folder, chosen == null ? "result.txt" : $"result-{string.Join('-', chosen)}.txt");
        var current = "";
        // If a part hangs, the test ends anyway and says where.
        using var limit = new Timer(
            _ =>
            {
                Console.Error.WriteLine($"FAIL {current}: no result after 5 minutes");
                Environment.Exit(1);
            },
            null,
            TimeSpan.FromMinutes(5),
            Timeout.InfiniteTimeSpan
        );
        foreach (var (name, part) in run)
        {
            current = name;
            try
            {
                var t = new SelfTest(folder, name);
                try
                {
                    await part(t);
                }
                catch (Exception e)
                {
                    t.Check($"{name}: {e}", false);
                }
                t._window.Close();
                log.AddRange(t._log);
                failed += t._failed;
            }
            catch (Exception e)
            {
                log.Add($"FAIL {name}: {e}");
                failed++;
            }
            // Written after every part, so that the result exists even if a later one crashes.
            File.WriteAllLines(result, log);
        }
        foreach (var line in log.Where(x => x.StartsWith("FAIL")))
            Console.Error.WriteLine(line);
        End(Math.Min(failed, 100));
    }

    internal static void End(int code)
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown(code);
        else
            Environment.Exit(code);
    }

    // ---------- Helpers ----------

    void Check(string what, bool ok)
    {
        _log.Add($"{(ok ? "OK  " : "FAIL")} {what}");
        if (!ok)
            _failed++;
    }

    /// <summary>Waits up to eight seconds for something that loads in the background.</summary>
    static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 80 && !done(); i++)
            await Task.Delay(100);
    }

    /// <summary>Windows and macOS provide file icons. Elsewhere only pictures have a thumbnail and the rest gets a drawn icon.</summary>
    static bool HasPicture(ShelfItem i) =>
        i.Icon != null || Platform.Current.GetType().Name is "LinuxPlatform" or "BarePlatform" && !i.Name.EndsWith(".png");

    void Settle()
    {
        _window.SettleForTest();
        Dispatcher.UIThread.RunJobs();
        _window.UpdateLayout();
    }

    void Click(Point p)
    {
        _window.MouseMove(p);
        _window.MouseDown(p, MouseButton.Left);
        _window.MouseUp(p, MouseButton.Left);
        Settle();
    }

    void HoverFirst()
    {
        Settle();
        _window.MouseMove(_window.WidgetGrid.TranslatePoint(new(32, 32), _window)!.Value);
    }

    void Shot(string name)
    {
        _window.Refresh();
        Settle();
        _window.Refresh();
        Settle();
        Picture.Save(_window, new(_window.Width, _window.Height), Path.Combine(_folder, name + ".png"));
    }

    void Sheet(Control c, Size size, double scale, string name)
    {
        c.Measure(size);
        c.Arrange(new(size));
        using var bmp = new RenderTargetBitmap(new((int)(size.Width * scale), (int)(size.Height * scale)), new(96 * scale, 96 * scale));
        bmp.Render(c);
        bmp.Save(Path.Combine(_folder, name + ".png"), new PngBitmapEncoderOptions());
    }

    void SampleLimits()
    {
        var soon = DateTimeOffset.Now.AddHours(2);
        _window.Chats[0].Limits = new(new(0.35, soon), new(0.78, soon.AddDays(2)));
        _window.Chats[0].Runs =
        [
            new("1", "Notch widgets", RunState.Busy),
            new("2", "Website", RunState.Busy),
            new("3", "Old", RunState.Idle),
        ];
        _window.Chats[1].Limits = new(new(0.1, soon), new(0.93, soon.AddDays(3)));
        _window.Chats[1].Runs = [new("1", "Quote", RunState.Waiting)];
    }

    void Only(string id, int wide, int high)
    {
        for (var i = 0; i < 6; i++)
            _window.SetWidget(i, "");
        _window.SetWidget(0, id);
        _window.PlaceWidget(id, new(0, 0, wide, high));
    }
}
