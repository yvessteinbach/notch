using System.IO.Compression;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Notch;

/// <summary>
/// «Notch --selftest ORDNER»: prüft die Logik und zeichnet jeden Zustand als PNG, ohne Bildschirm.
/// Mit «--teil NAME» läuft nur ein Teil. Die Teile haben eigene Ordner und dürfen gleichzeitig laufen.
/// </summary>
internal sealed class SelfTest
{
    public static bool Running { get; private set; }

    readonly string _folder, _data;
    readonly List<string> _log = [];
    readonly NotchWindow w;
    int _failed;

    SelfTest(string folder, string part)
    {
        _folder = folder;
        _data = Path.Combine(folder, "data-" + part);
        Settings.Folder = Path.Combine(folder, "state-" + part);
        foreach (var old in new[] { _data, Settings.Folder }) if (Directory.Exists(old)) Directory.Delete(old, true);
        new Settings { Language = "de" }.Save();
        w = new NotchWindow(Settings.Load());
        w.Show();
    }

    public static async void Run(string folder, string[] options)
    {
        Running = true;
        folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(folder);
        if (options.Contains("--eigene-symbole")) Icons.Drawn = true;
        var parts = new (string Name, Func<SelfTest, Task> Run)[]
        {
            ("ablage", t => t.Files()), ("musik", t => t.Music()), ("raster", t => t.Grid_()), ("groessen", t => t.Sizes()), ("limits", t => t.Limits_()),
            ("hud", t => t.Huds()), ("chat", t => t.Chat()), ("sprache", t => t.Language()), ("kamera", t => t.Cutout()), ("clis", t => t.Clis()), ("unix", t => t.Unix()),
            ("claude", t => t.Live("claude")), ("chatgpt", t => t.Live("chatgpt"))
        };
        var chosen = Array.IndexOf(options, "--teil") is >= 0 and var i && i + 1 < options.Length ? options[i + 1].Split(',') : null;
        // Echte Gespräche brauchen vom Kontingent, darum nur auf Wunsch.
        var run = parts.Where(p => chosen?.Contains(p.Name) ?? (p.Name is not ("claude" or "chatgpt") || options.Contains("--" + p.Name))).ToArray();
        var log = new List<string>();
        var failed = run.Length == 0 ? 1 : 0;
        foreach (var (name, part) in run)
        {
            var t = new SelfTest(folder, name);
            try { await part(t); }
            catch (Exception e) { t.Check($"{name}: {e}", false); }
            t.w.Close();
            log.AddRange(t._log);
            failed += t._failed;
        }
        File.WriteAllLines(Path.Combine(folder, chosen == null ? "result.txt" : $"result-{string.Join('-', chosen)}.txt"), log);
        End(failed);
    }

    static void End(int code) => ((IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!).Shutdown(code);

    // ---------- Werkzeug ----------

    void Check(string what, bool ok) { _log.Add($"{(ok ? "OK  " : "FAIL")} {what}"); if (!ok) _failed++; }

    /// <summary>Wartet höchstens acht Sekunden, ob etwas eintrifft, das im Hintergrund lädt.</summary>
    static async Task Until(Func<bool> done) { for (var i = 0; i < 80 && !done(); i++) await Task.Delay(100); }

    /// <summary>Dateisymbole vom System gibt es auf Windows und Mac. Sonst haben nur Bilder eine Vorschau, der Rest ein eigenes Symbol.</summary>
    static bool HasPicture(ShelfItem i) => i.Icon != null || Platform.Current.GetType().Name is "LinuxPlatform" or "BarePlatform" && !i.Name.EndsWith(".png");

    void Settle() { w.SettleForTest(); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
    void Click(Point p) { w.MouseMove(p); w.MouseDown(p, MouseButton.Left); w.MouseUp(p, MouseButton.Left); Settle(); }
    void HoverFirst() { Settle(); w.MouseMove(w.WidgetGrid.TranslatePoint(new(32, 32), w)!.Value); }

    void Shot(string name)
    {
        w.Refresh(); Settle(); w.Refresh(); Settle();
        var size = new PixelSize((int)w.Width * 2, (int)w.Height * 2);
        using var stage = new RenderTargetBitmap(size, new(192, 192));
        stage.Render(w.Stage);
        using var all = new RenderTargetBitmap(size, new(192, 192));
        using (var dc = all.CreateDrawingContext())
        {
            var area = new Rect(0, 0, w.Width, w.Height);
            dc.DrawRectangle(new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0.87, 0.5, RelativeUnit.Relative), GradientStops = { new(Color.FromRgb(0x6C, 0x86, 0xA8), 0), new(Color.FromRgb(0xC9, 0xB8, 0xA6), 1) } }, null, area);
            dc.DrawImage(stage, new Rect(0, 0, size.Width, size.Height), area);
        }
        all.Save(Path.Combine(_folder, name + ".png"), new PngBitmapEncoderOptions());
    }

    void Sheet(Control c, Size size, double scale, string name)
    {
        c.Measure(size); c.Arrange(new(size));
        using var bmp = new RenderTargetBitmap(new((int)(size.Width * scale), (int)(size.Height * scale)), new(96 * scale, 96 * scale));
        bmp.Render(c);
        bmp.Save(Path.Combine(_folder, name + ".png"), new PngBitmapEncoderOptions());
    }

    static Bitmap Art()
    {
        using var b = new RenderTargetBitmap(new(300, 300));
        using (var dc = b.CreateDrawingContext())
        {
        dc.DrawRectangle(new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0.5, 0.87, RelativeUnit.Relative), GradientStops = { new(Color.FromRgb(0x1B, 0x2A, 0x6B), 0), new(Color.FromRgb(0xE8, 0x5D, 0x4A), 1) } }, null, new Rect(0, 0, 300, 300));
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x7A)), null, new Point(190, 120), 60, 60);
        }
        // Über eine Datei wie ein echtes Cover.
        var png = new MemoryStream();
        b.Save(png, new PngBitmapEncoderOptions());
        png.Position = 0;
        return new(png);
    }

    void SampleLimits()
    {
        var soon = DateTimeOffset.Now.AddHours(2);
        w.Chats[0].Limits = new(new(0.35, soon), new(0.78, soon.AddDays(2))); w.Chats[0].Runs = [new("1", "Notch-Widgets", RunState.Busy), new("2", "Website", RunState.Busy), new("3", "Alt", RunState.Idle)];
        w.Chats[1].Limits = new(new(0.1, soon), new(0.93, soon.AddDays(3))); w.Chats[1].Runs = [new("1", "Offerte", RunState.Waiting)];
    }

    void Only(string id, int wide, int high) { for (var i = 0; i < 6; i++) w.SetWidget(i, ""); w.SetWidget(0, id); w.PlaceWidget(id, new(0, 0, wide, high)); }

    // ---------- Teile ----------

    async Task Files()
    {
        Directory.CreateDirectory(Path.Combine(_data, "Fotos", "leer"));
        Directory.CreateDirectory(Path.Combine(_data, "b"));
        var a = Path.Combine(_data, "Offerte.txt"); File.WriteAllText(a, "eins");
        var a2 = Path.Combine(_data, "b", "Offerte.txt"); File.WriteAllText(a2, "zwei");
        File.WriteAllText(Path.Combine(_data, "Fotos", "x.txt"), "drei");
        var pic = Path.Combine(_data, "Wallpaper.png");
        var cover = Art();
        cover.Save(pic, new PngBitmapEncoderOptions());
        // Ablage
        Shot("01-ruhe");
        var (mk, accent) = (w.Media, w.Media.Accent);
        (mk.HasMedia, mk.IsPlaying, mk.Cover, mk.Accent) = (true, true, cover, MediaService.AccentOf(cover));
        for (var i = 0; i < 12; i++) w.WaveForTest.Push(0.6);
        Shot("01b-musik-klein");
        (mk.HasMedia, mk.IsPlaying, mk.Cover, mk.Accent) = (false, false, null, accent);
        // Hineinziehen wie aus dem Explorer
        w.Open(0); Settle();
        var drop = new DataTransfer();
        await ClipItem.AddFiles(drop, w.StorageProvider, [a]);
        foreach (var step in new[] { RawDragEventType.DragEnter, RawDragEventType.DragOver, RawDragEventType.Drop }) w.DragDrop(new(w.Width / 2, 100), step, drop, DragDropEffects.Copy);
        Settle();
        Check("Ablage: Hineinziehen legt die Datei ab", w.Shelf.Items.Count == 1 && w.Shelf.Items[0].FullPath == a && w.Page1.IsVisible);
        w.Shelf.Items.Clear();
        w.Open(0); Shot("02-start-leer");
        w.Open(1); Shot("03-ablage-leer");
        w.AddFiles([a, a2, Path.Combine(_data, "Fotos"), pic, a, Path.Combine(_data, "gibtsnicht")]);
        Check("Ablage: Duplikate und fehlende Dateien ignoriert", w.Shelf.Items.Count == 4);
        Settle();
        Check("Ablage: Liste und Fusszeile sind da", w.ShelfScroll.IsVisible && w.ShelfActions.IsVisible && !w.ShelfEmpty.IsVisible);
        await Until(() => w.Shelf.Items.All(HasPicture));
        Check("Ablage: Vorschaubilder geladen", w.Shelf.Items.All(HasPicture));
        await w.ZipSelection();
        var zipPath = Path.Combine(_data, "Archiv.zip");
        using (var zip = ZipFile.OpenRead(zipPath))
        {
            var names = zip.Entries.Select(x => x.FullName).ToHashSet();
            Check("ZIP: gleichnamige Dateien und Ordner enthalten", names.IsSupersetOf(["Offerte.txt", "Offerte (2).txt", "Fotos/x.txt", "Wallpaper.png"]));
        }
        Check("ZIP: landet in der Ablage", w.Shelf.Items.Any(i => i.FullPath == zipPath));
        Check("ZIP: überschreibt nie", Shelf.Unique(zipPath).EndsWith("Archiv (2).zip"));
        Check("Ablage: überlebt Neustart", new Shelf(Settings.Load()).Items.Count == 5);
        w.Shelf.Items[1].Selected = true;
        await Until(() => w.Shelf.Items.All(HasPicture));
        Check("ZIP: Symbol geladen", w.Shelf.Items.All(HasPicture));
        Shot("04-ablage");
        w.Shelf.Items.Clear();
        Check("Leeren: Originale bleiben erhalten", File.Exists(a) && File.Exists(a2) && File.Exists(pic));

        // Zwischenablage (ohne die echte anzufassen)
        w.Open(2); Shot("05-kopiert-leer");
        foreach (var t in new[] { "dotnet publish -c Release", "https://getdroppy.app/", "Guten Tag\r\n\r\nVielen Dank für Ihre Anfrage. Gerne sende ich Ihnen die Offerte bis Freitag zu, damit Sie sie intern besprechen können.", "#FFB340" })
            w.Clips.Add(new() { Text = t });
        w.Clips.Add(new() { Image = cover });
        w.Clips.Add(new() { Files = [a, pic] });
        w.Clips.Add(new() { Text = "#FFB340" });
        Check("Verlauf: Doppeltes rutscht nach oben", w.Clips.Items.Count == 6 && w.Clips.Items[0].Text == "#FFB340");
        Shot("06-kopiert");
        for (var i = 0; i < 80; i++) w.Clips.Add(new() { Text = "n" + i });
        Check("Verlauf: auf 50 begrenzt", w.Clips.Items.Count == 50);
        static DataTransfer Copied(string? mark, byte[]? value = null)
        {
            var item = DataTransferItem.CreateText("x");
            if (mark != null) item.Set(DataFormat.CreateBytesPlatformFormat(mark), value ?? new byte[4]);
            var d = new DataTransfer(); d.Add(item); return d;
        }
        if (Platform.Current.PrivateFormats is [var mark, ..])
            Check("Verlauf: Passwortmanager werden übersprungen", await ClipboardHistory.IsPrivate(Copied(mark)) && await ClipboardHistory.IsPrivate(Copied("CanIncludeInClipboardHistory")) && !await ClipboardHistory.IsPrivate(Copied(null)));

    }

    async Task Music()
    {
        var cover = Art();
        // Fokus
        w.Open(3); Shot("07-fokus");
        w.Timer.Set(TimeSpan.FromMinutes(25)); w.Timer.Toggle();
        await Task.Delay(1300);
        w.Timer.Toggle();
        var left = w.Timer.Left;
        await Task.Delay(400);
        Check("Timer: läuft und hält bei Pause an", left < TimeSpan.FromSeconds(1499) && w.Timer.Left == left);
        Shot("08-fokus-pause");
        w.Close_(); Shot("09-timer-klein");
        var done = false; w.Timer.Finished += () => done = true;
        w.Timer.Set(TimeSpan.FromMilliseconds(300)); w.Timer.Toggle();
        await Task.Delay(1000);
        Check("Timer: meldet das Ende", done && !w.Timer.Running);
        Shot("10-zeit-um");
        w.Timer.Set(TimeSpan.FromMinutes(25));

        // Musik mit Beispieldaten
        var m = w.Media;
        m.HasMedia = m.IsPlaying = m.CanSeek = true; m.Title = "Ein Lied mit einem ziemlich langen Titel"; m.Artist = "Beispielband";
        m.Cover = cover; m.Accent = MediaService.AccentOf(cover); m.Duration = TimeSpan.FromSeconds(247); m.Position = TimeSpan.FromSeconds(92);
        w.Open(0); Shot("11-start-musik");
        w.ToastForTest("Ein Lied mit Titel  ·  Beispielband");
        w.Close_();
        for (var i = 0; i < 12; i++) w.WaveForTest.Push(0.6);
        Shot("12-titelwechsel");
        w.HintForTest(true); Shot("13-ziehen");
        w.HintForTest(false);

        // Welle
        double Wave(double peak) { var x = new Waveform(); for (var i = 0; i < 30; i++) x.Push(peak); return x.Highest; }
        Check("Welle: bewegt sich auch bei leiser Musik, bei Stille nicht", Wave(0.02) > 0.6 && Wave(0.9) > 0.6 && Wave(0) == 0 && Wave(1e-9) < 0.01);

        // Akku: alle Zustände untereinander, vierfach vergrössert
        Check("Akku: Farben nach Ladestand und Stromsparmodus", BatteryIcon.ColorOf(1, false) == BatteryIcon.ColorOf(0.1, false)
            && BatteryIcon.ColorOf(0.09, true) == BatteryIcon.ColorOf(0.05, false)
            && new[] { BatteryIcon.ColorOf(1, false), BatteryIcon.ColorOf(0.2, true), BatteryIcon.ColorOf(0.09, false) }.Distinct().Count() == 3);
        var states = new StackPanel { Background = Brushes.Black };
        foreach (var (level, saver, plugged) in new[] { (1, false, false), (0.6, false, false), (0.2, true, false), (0.09, true, false), (0.02, false, false), (1, false, true), (0.4, false, true), (0.2, true, true), (0.05, false, true) })
        {
            var icon = new BatteryIcon { Width = 27, Height = 13, Margin = new(6, 4, 6, 4) };
            icon.Show(level, saver, plugged);
            states.Children.Add(icon);
        }
        Sheet(states, new(39, 189), 4, "akku");
    }

    async Task Grid_()
    {
        // Widgets
        Check("Raster: kaputte Einstellungen werden repariert", Widgets.Normalize(["claude", "claude", "quatsch", null!]).SequenceEqual(["claude", "", "", "", "", ""]));
        Check("Raster: Mitte und Rand treffen den richtigen Platz", NotchWindow.SlotAt(new(100, 100)) == 4 && NotchWindow.SlotAt(new(-20, 10)) == -1 && NotchWindow.SlotAt(new(230, 10)) == -1);
        w.Open(0);
        w.PlaceWidget("claude", new(2, 1, 1, 1));
        Check("Raster: Tauschen überlebt Neustart", Settings.Load().Widgets is ["", _, _, _, _, "claude"]);
        w.PlaceWidget("claude", new(0, 0, 1, 1));
        w.SetWidget(2, ""); w.SetWidget(3, "");
        w.Open(4);
        await w.FillPicker();
        await Task.Delay(2500);
        var apps = (await AppEntry.AllAsync()).Count;
        if (apps == 0) _log.Add("     Keine Apps auf diesem System, Raster nur mit Widgets geprüft");
        Check("Auswahl: Apps gefunden, keine Weblinks", w.PickerList.Children.Count == apps && !AppEntry.IsApp("https://nodejs.org/", "Node.js website"));
        Check("Auswahl: Widgets und Apps getrennt", w.PickerWidgets.Children.Count == 4
            && w.PickerWidgets.Children.All(x => Widgets.AppOf((string)x.Tag!) == null)
            && w.PickerList.Children.All(x => Widgets.AppOf((string)x.Tag!) != null));
        Shot("14-auswahl");
        w.Search.Text = "akku"; await w.FillPicker();
        Check("Auswahl: leere Gruppe ohne Titel", w.PickerWidgets.Children.Count + w.PickerList.Children.Count > 0
            && (w.PickerWidgetsHead.IsVisible) == (w.PickerWidgets.Children.Count > 0)
            && (w.PickerAppsHead.IsVisible) == (w.PickerList.Children.Count > 0));
        Shot("14b-auswahl-suche");
        w.Search.Text = ""; await w.FillPicker();
        w.SetWidget(2, "focus"); w.SetWidget(3, "battery");
        var app = w.PickerList.Children.Select(x => (string)x.Tag!).FirstOrDefault() ?? Widgets.AppId(new("x", "Beispiel"));
        w.SetWidget(5, app);
        Check("Auswahl: App landet im Raster", Settings.Load().Widgets[5] == app);
        await Task.Delay(500);
        w.Open(0); Shot("15-raster-voll");
        w.SetWidget(5, "");

        // Vergrössern mit der Maus, ohne echte Maus
        string Now() => string.Join(" ", w.WidgetGrid.Children.Where(x => (string?)ToolTip.GetTip(x) != "Widget hinzufügen")
            .Select(x => $"{ToolTip.GetTip(x)}:{Canvas.GetLeft(x)},{Canvas.GetTop(x)},{x.Width}x{x.Height}").Order());
        w.SetWidget(2, ""); w.SetWidget(3, "system"); w.SetWidget(4, "");
        var before = Now();
        w.EditMode(true);
        w.StartResize("system", new(0, 1, 1, 1), NotchWindow.Edges.Right | NotchWindow.Edges.Top, new(60, 76));
        w.OnResizeMove(new(135, 74));
        Check("Ziehen: rastet auf zwei Kacheln ein, ohne schon zu speichern", Now().Contains("Auslastung:0,72,136x64") && Settings.Load().WidgetSizes.Count == 0);
        w.OnResizeMove(new(135, 10));
        Check("Ziehen: 2x2 schiebt die anderen zur Seite", Now().Contains("Auslastung:0,0,136x136") && Now().Contains(":144,0,64x64") && Now().Contains(":144,72,64x64"));
        Shot("19-vergroessern");
        w.OnResizeMove(new(62, 76));
        Check("Ziehen: zurück stellt alles wieder her", Now() == before);
        w.OnResizeMove(new(135, 10)); w.EndResize(false);
        Check("Ziehen: Abbruch stellt alles wieder her", Now() == before);
        w.StartResize("system", new(0, 1, 1, 1), NotchWindow.Edges.Right, new(60, 100));
        w.OnResizeMove(new(135, 100)); w.EndResize(true);
        Check("Ziehen: Loslassen speichert", Settings.Load().WidgetSizes is { Count: 1 } z && z["system"] == "2x1");
        w.PlaceWidget("system", new(0, 1, 1, 1));
        int Tools() => w.WidgetGrid.Children.OfType<Grid>().SelectMany(x => x.Children).Count(x => x is Button or Canvas && x.IsVisible);
        Shot("20-griffe");
        Check("Bearbeiten: Kreuz und Griff an jedem Widget", Tools() == 6 && w.EditDone.IsVisible);
        w.Open(4); w.Open(0);
        Check("Bearbeiten: bleibt nach der Auswahl an", Tools() == 6);
        w.EditMode(false); HoverFirst(); Shot("22-ohne-bearbeiten");
        Check("Bearbeiten: sonst auch beim Darüberfahren nichts", Tools() == 0 && w.EditDone.IsVisible == false);
        w.EditMode(true); w.Close_(); w.Open(0);
        Check("Bearbeiten: Schliessen beendet es", Tools() == 0);
        w.EditMode(true);
        w.SetWidget(4, "focus"); w.SetWidget(5, "battery"); Shot("21-griffe-unten"); w.EditMode(false);
        w.SetWidget(4, ""); w.SetWidget(5, "");


        // Dasselbe mit einer echten Maus, vom Drücken bis zum Loslassen
        w.EditMode(false);
        foreach (var (slot, id) in new[] { (0, "claude"), (1, "date"), (2, ""), (3, "system"), (4, ""), (5, "") }) w.SetWidget(slot, id);
        w.Open(0); Settle();
        Point At(double x, double y) => w.WidgetGrid.TranslatePoint(new(x, y), w)!.Value;
        void Drag(Point from, Point to) { w.MouseMove(from); w.MouseDown(from, MouseButton.Left); w.MouseMove(from + (to - from) / 2, RawInputModifiers.LeftMouseButton); w.MouseMove(to, RawInputModifiers.LeftMouseButton); w.MouseUp(to, MouseButton.Left); Settle(); }
        Drag(At(32, 32), At(176, 104));
        Check("Maus: Widget auf einen freien Platz ziehen", Settings.Load().Widgets is ["", "date", "", "system", "", "claude"]);
        w.MouseDown(At(104, 32), MouseButton.Right); w.MouseUp(At(104, 32), MouseButton.Right); Settle();
        Check("Maus: Rechtsklick startet das Bearbeiten", Tools() == 6);
        Drag(At(62, 104), At(130, 104));
        Check("Maus: am Rand ziehen vergrössert", Settings.Load().WidgetSizes.GetValueOrDefault("system") == "2x1");
        w.EditMode(false);
        Click(At(32, 32));
        Check("Maus: Klick auf das Plus öffnet die Auswahl", w.Page4.IsVisible);
        w.Open(0); Settle(); Click(At(176, 104));
        Check("Maus: Klick auf Claude öffnet den Chat", w.Page5.IsVisible && w.Chat.Id == "claude");
        Click(w.Gear.TranslatePoint(new(14, 14), w)!.Value);
        Check("Maus: Zahnrad öffnet die Einstellungen", w.Page6.IsVisible);
        Click(w.Tab3.TranslatePoint(new(20, 14), w)!.Value);
        Check("Maus: Reiter wechselt die Seite", w.Page3.IsVisible);
    }

    async Task Sizes()
    {
        var app = Widgets.AppId((await AppEntry.AllAsync()).FirstOrDefault() ?? new("x", "Beispiel"));
        // Grössen
        static string Map(Board b) => string.Join(" ", b.Items.OrderBy(i => i.At.Slot).Select(i => $"{i.Id}:{i.At.Slot}:{i.At.W}x{i.At.H}"));
        var three = Board.Load(["claude", "date", "", "system", "", ""], null);
        Check("Grösse: Nachbar rückt auf den freien Platz", Map(three.Place("claude", new(0, 0, 2, 1))!) == "claude:0:2x1 date:2:1x1 system:3:1x1");
        Check("Grösse: von der unteren Reihe nach oben und rechts", Map(three.Place("system", new(0, 0, 2, 2))!) is "system:0:2x2 claude:2:1x1 date:5:1x1" or "system:0:2x2 date:2:1x1 claude:5:1x1");
        Check("Grösse: kein Platz, keine Änderung", three.Place("system", new(0, 0, 3, 2)) == null && three.Place("date", new(2, 0, 2, 1)) == null);
        var wide = three.Place("claude", new(0, 0, 2, 1))!;
        Check("Grösse: grosses Widget tauscht mit zwei kleinen", Map(wide.Place("claude", new(0, 1, 2, 1))!) is var m2 && m2.Contains("claude:3:2x1") && m2.Contains("date:2:1x1") && m2.Contains("system:0:1x1"));
        Check("Grösse: Unsinn in den Einstellungen wird zu 1x1", Map(Board.Load(["claude", "date", "", "", "", "system"], new Dictionary<string, string> { ["claude"] = "2x1", ["date"] = "x", ["system"] = "2x1" })) == "claude:0:1x1 date:1:1x1 system:5:1x1");
        Check("Grösse: Ziehen rastet ein und bleibt im Raster", NotchWindow.Pull(new(0, 1, 1, 1), false, true, true, false, new(60, -50)) == new Area(0, 0, 2, 2)
            && NotchWindow.Pull(new(1, 0, 2, 1), true, false, false, false, new(500, 0)) == new Area(2, 0, 1, 1)
            && NotchWindow.Pull(new(0, 0, 1, 1), false, true, false, true, new(30, 30)) == new Area(0, 0, 1, 1));
        SampleLimits();
        var m = w.Media;
        var cover = Art();
        (m.HasMedia, m.IsPlaying, m.CanSeek, m.Title, m.Artist, m.Cover, m.Accent, m.Duration, m.Position) = (true, true, true, "Ein Lied mit einem ziemlich langen Titel", "Beispielband", cover, MediaService.AccentOf(cover), TimeSpan.FromSeconds(247), TimeSpan.FromSeconds(92));
        int Pictures() => w.WidgetGrid.GetVisualDescendants().OfType<Image>().Count(x => x.Source != null);
        w.Open(0); Settle();
        foreach (var id in new[] { "claude", "chatgpt", "volume", "date", "focus", "battery", "system", app })
            foreach (var (wide2, high) in new[] { (2, 1), (3, 1), (1, 2), (2, 2), (3, 2) })
            {
                Only(id, wide2, high);
                if (id == app) await Until(() => Pictures() > 0);
                Shot($"groesse-{(id == app ? "app" : id)}-{wide2}x{high}");
            }
        Check("Grösse: überlebt Neustart", Settings.Load() is var again && Map(Board.Load(again.Widgets, again.WidgetSizes)) == app + ":0:3x2");

    }

    Task Limits_()
    {
        SampleLimits();
        // Limits und Status
        w.SetWidget(0, "claude"); w.SetWidget(1, "chatgpt"); w.Open(0); Shot("23-limits");
        w.Chats[0].Limits = null; w.Chats[0].Runs = []; Shot("24-limits-unbekannt");
        System.Text.Json.JsonElement Json(string s) => System.Text.Json.JsonDocument.Parse(s).RootElement;
        Check("Limits: Claude", ClaudeChat.ParseLimits(Json("""{"type":"control_response","response":{"response":{"rate_limits":{"five_hour":{"utilization":35,"resets_at":"2099-12-24T17:10:00+00:00"},"seven_day":null}}}}""")) is { Session: { Used: 0.35, Now: 0.35 }, Week: null });
        Check("Limits: ChatGPT, auch wenn nur die Woche kommt", ChatGptChat.ParseLimits(Json("""{"id":2,"result":{"rateLimits":{"primary":{"usedPercent":41,"windowDurationMins":10080,"resetsAt":4000000000},"secondary":null}}}""")) is { Session: null, Week.Used: 0.41 });
        Check("Limits: nach dem Zurücksetzen wieder leer", new Limit(0.8, DateTimeOffset.Now.AddMinutes(-1)).Now == 0);
        const string Head = "{\"type\":\"session_meta\",\"payload\":{\"cwd\":\"C:\\\\coding\\\\notch\",\"originator\":\"codex\"}}";
        string Line(string type) => "{\"timestamp\":\"x\",\"type\":\"event_msg\",\"payload\":{\"type\":\"" + type + "\"}}\n";
        Check("Status: Codex arbeitet, fertig, abgebrochen, eigene ausgeblendet", ChatGptChat.ParseLog("a", Head, Line("task_complete") + Line("task_started")).Run is { State: RunState.Busy, Name: "notch" }
            && ChatGptChat.ParseLog("a", Head, Line("task_started") + Line("task_complete")).Run?.State == RunState.Idle && ChatGptChat.ParseLog("a", Head, Line("task_started") + Line("turn_aborted")).Run?.State == RunState.Idle
            && ChatGptChat.ParseLog("a", Head.Replace("\"codex\"", "\"notch\""), Line("task_started")).Run == null);
        var told = new List<string>();
        var watch = new ClaudeChat(Settings.Load());
        watch.Attention += r => told.Add(r.Id + r.State);
        var t0 = DateTime.UtcNow;
        watch.Apply([new("lang", "", RunState.Busy), new("kurz", "", RunState.Idle), new("frage", "", RunState.Busy)], t0);
        watch.Apply([new("lang", "", RunState.Busy), new("kurz", "", RunState.Busy), new("frage", "", RunState.Waiting)], t0.AddSeconds(30));
        watch.Apply([new("lang", "", RunState.Idle), new("kurz", "", RunState.Idle), new("frage", "", RunState.Waiting)], t0.AddSeconds(35));
        Check("Status: meldet lange Arbeit und Fragen, kurze Antworten nicht", told.SequenceEqual(["frageWaiting", "langIdle"]));

        return Task.CompletedTask;
    }

    async Task Huds()
    {
        // System-Anzeigen
        w.Close_();
        foreach (var (name, hud) in new (string, NotchWindow.Hud)[]
        {
            ("laut", NotchWindow.VolumeHud(64, false)), ("voll", NotchWindow.VolumeHud(100, false)), ("stumm", NotchWindow.VolumeHud(30, true)),
            ("hell", new("\uE706", "Helligkeit", "80", 0.8)), ("laedt", NotchWindow.PowerHud(false, true, 82, 82)!), ("akkubetrieb", NotchWindow.PowerHud(true, false, 82, 82)!),
            ("leer", NotchWindow.PowerHud(false, false, 21, 20)!), ("caps", new("\uE72E", "Feststelltaste", "Ein")), ("geraet", new("\uE7F6", "WH-1000XM4", "38 %"))
        }) { w.ShowHud(hud); Shot("hud-" + name); }
        w.Open(0); w.ShowHud(NotchWindow.VolumeHud(64, false)); Shot("hud-offen");
        Check("HUD: offen anstelle der Uhr", w.HudOpen.IsVisible && w.Status.Opacity == 0);
        w.ShowHud(NotchWindow.PowerHud(false, true, 82, 82)!); Shot("hud-offen-laedt");
        await Task.Delay(2900);
        Check("HUD: verschwindet von selbst", w.HudOpen.IsVisible == false && w.Status.Opacity == 1);
        Check("HUD: Akku meldet sich nur bei Wechsel und an den Schwellen", NotchWindow.PowerHud(false, false, 20, 19) == null && NotchWindow.PowerHud(true, true, 80, 81) == null
            && NotchWindow.PowerHud(false, false, 11, 9)?.Text == "Akku fast leer" && NotchWindow.PowerHud(true, true, 99, 100)?.Text == "Vollgeladen");
        Check("Lautstärke: Zweierschritte wie Windows", Volume.Next(50, 1) == 52 && Volume.Next(51, 1) == 52 && Volume.Next(51, -1) == 50 && Volume.Next(50, -1) == 48 && Volume.Next(100, 1) == 100 && Volume.Next(0, -1) == 0);
        Check("Lautstärke: Gerätename", Volume.Friendly("Lautsprecher", "Realtek(R) Audio") == "Lautsprecher" && Volume.Friendly("Kopfhörer", "WH-1000XM4") == "WH-1000XM4");
        _log.Add($"     Gerät: {w.Volume.Device}, {w.Volume.Percent} %, stumm: {w.Volume.Muted}");

    }

    async Task Chat()
    {
        // Claude mit aufgezeichneten Zeilen
        w.Open(5); Shot("16-claude-leer");
        var c = w.Chat;
        string Delta(string t) => System.Text.Json.JsonSerializer.Serialize(new { type = "stream_event", @event = new { type = "content_block_delta", delta = new { type = "text_delta", text = t } } });
        c.Messages.Add(new(ChatRole.User, "Wie finde ich heraus, welcher Prozess Port 3000 belegt?"));
        c.Handle("""{"type":"system","subtype":"init","session_id":"abc"}""");
        c.Handle(Delta("Das geht mit **PowerShell**:\n\n```powershell\nGet-Process -Id (Get-NetTCPConnection -LocalPort 3000).OwningProcess\n```\n\n"));
        c.Handle(Delta("- `OwningProcess` ist die Prozessnummer\n- Beenden kannst du ihn danach mit `Stop-Process`"));
        c.Handle("""{"type":"stream_event","parent_tool_use_id":"x","event":{"type":"content_block_delta","delta":{"type":"text_delta","text":"UNTERAGENT"}}}""");
        c.Handle("""{"type":"result","subtype":"success","is_error":false,"result":"","permission_denials":[{"tool_name":"Bash"},{"tool_name":"Bash"}]}""");
        Check("Claude: Text gesammelt, Unteragenten ausgeblendet", c.SessionId == "abc" && c.Messages[1].Text.Contains("Stop-Process") && !c.Messages[1].Text.Contains("UNTERAGENT"));
        Check("Claude: verweigerte Werkzeuge gemeldet", c.Messages[2] is { Role: ChatRole.Note } n && n.Text.StartsWith("Nicht erlaubt: Bash."));
        await Task.Delay(100);
        Shot("17-claude");

        // ChatGPT mit aufgezeichneten Zeilen, während das Gespräch mit Claude stehen bleibt
        w.ChatInput.Text = "Entwurf";
        w.OpenChat("chatgpt"); Shot("16-chatgpt-leer");
        var g = w.Chat;
        string Event(string method, object p) => System.Text.Json.JsonSerializer.Serialize(new { method, @params = p });
        g.Messages.Add(new(ChatRole.User, "Wie finde ich heraus, welcher Prozess Port 3000 belegt?"));
        g.Handle("""{"id":2,"result":{"thread":{"id":"t1"}}}""");
        g.Handle(Event("item/started", new { threadId = "t1", item = new { type = "agentMessage" } }));
        g.Handle(Event("item/agentMessage/delta", new { threadId = "t1", delta = "Mit **PowerShell**:\n\n```powershell\nGet-NetTCPConnection -LocalPort 3000\n```" }));
        g.Handle(Event("item/agentMessage/delta", new { threadId = "anderes", delta = "UNTERAGENT" }));
        await Task.Delay(100);
        Check("ChatGPT: Text gesammelt, Unteragenten ausgeblendet", g.SessionId == "t1" && g.Messages.Count == 2 && g.Messages[1].Text.Contains("NetTCP") && !g.Messages[1].Text.Contains("UNTERAGENT"));
        Shot("17-chatgpt");
        g.Handle("""{"id":7,"method":"mcpServer/elicitation/request","params":{"threadId":"t1","serverName":"brain"}}""");
        g.Handle(Event("turn/completed", new { threadId = "t1", turn = new { status = "completed" } }));
        Check("Chat: eigener Entwurf pro Gespräch", w.ChatInput.Text == "");
        w.OpenChat("claude");
        Check("Chat: Wechsel behält Gespräch und Entwurf", w.Chat == c && w.ChatList.Children.Count == 3 && w.ChatInput.Text == "Entwurf");
        w.ChatInput.Text = "";
        g.Reset();
        c.Reset();

    }

    async Task Language()
    {
        Directory.CreateDirectory(Path.Combine(_data, "Fotos", "leer"));
        Directory.CreateDirectory(Path.Combine(_data, "b"));
        var a = Path.Combine(_data, "Offerte.txt"); File.WriteAllText(a, "eins");
        var a2 = Path.Combine(_data, "b", "Offerte.txt"); File.WriteAllText(a2, "zwei");
        File.WriteAllText(Path.Combine(_data, "Fotos", "x.txt"), "drei");
        var pic = Path.Combine(_data, "Wallpaper.png");
        var cover = Art();
        cover.Save(pic, new PngBitmapEncoderOptions());
        var m = w.Media;
        m.HasMedia = m.IsPlaying = m.CanSeek = true; m.Cover = cover; m.Accent = MediaService.AccentOf(cover); m.Duration = TimeSpan.FromSeconds(247); m.Position = TimeSpan.FromSeconds(92);
        foreach (var t in new[] { "dotnet publish -c Release", "https://getdroppy.app/" }) w.Clips.Add(new() { Text = t });
        var soon = DateTimeOffset.Now.AddHours(2);
        // Sprache: jede Seite auf Englisch, dabei fällt jeder Text ohne Übersetzung auf
        w.Open(NotchWindow.PageSettings); Shot("25-einstellungen");
        Check("Sprache: beginnt auf Deutsch", (string?)w.Tab0.Content == "Start" && w.SettingsList.Children.Count == 6);
        w.SetLanguage("en");
        await Task.Delay(100);
        Shot("en-einstellungen");
        Check("Sprache: wechselt sofort und wird gespeichert", (string?)w.Tab0.Content == "Home" && Settings.Load().Language == "en"
            && w.SettingsList.Children[0] is Grid first && first.Children[0] is TextBlock { Text: "Language" });
        w.AddFiles([a, pic]); w.Open(1); Shot("en-ablage"); w.Shelf.Items.Clear(); Shot("en-ablage-leer");
        w.Open(2); Shot("en-kopiert"); w.Clips.Items.Clear(); Shot("en-kopiert-leer");
        w.Open(3); Shot("en-fokus");
        w.Open(4); await w.FillPicker(); Shot("en-auswahl");
        w.Open(5); Shot("en-chat");
        (m.Title, m.Artist) = ("Late Night Drive", "Sample Band");
        w.Chats[0].Limits = new(new(0.35, soon), new(0.58, soon.AddDays(2))); w.Chats[0].Runs = [new("1", "Website", RunState.Busy)];
        w.Chats[1].Limits = new(new(0.8, soon), new(0.4, soon.AddDays(3))); w.Chats[1].Runs = [new("1", "Quote", RunState.Waiting)];
        for (var i = 0; i < 6; i++) w.SetWidget(i, "");
        foreach (var (slot, id) in new[] { (0, "claude"), (1, "chatgpt"), (2, "date"), (3, "focus"), (4, "volume"), (5, "system") }) w.SetWidget(slot, id);
        w.Open(0); Shot("en-start");
        foreach (var id in new[] { "claude", "chatgpt", "volume", "date", "focus", "battery", "system" })
            foreach (var (wide2, high) in new[] { (1, 1), (2, 1), (3, 1), (1, 2), (2, 2), (3, 2) }) { Only(id, wide2, high); Shot($"en-groesse-{id}-{wide2}x{high}"); }
        w.Close_();
        w.ShowHud(NotchWindow.PowerHud(false, false, 21, 20)!); Shot("en-hud-leer");
        Check("Sprache: nichts bleibt unübersetzt" + string.Concat(Lang.Missing.Select(x => $"\n     fehlt: {x}")), Lang.Missing.Count == 0);
        w.SetLanguage("de");
        Check("Sprache: zurück auf Deutsch", (string?)w.Tab0.Content == "Start" && Widgets.NameOf("volume") == "Lautstärke");

    }

    /// <summary>MacBook mit Kamera im Bildschirm: Der Inhalt weicht ihr aus.</summary>
    Task Cutout()
    {
        w.CutoutForTest(new(185, 32));
        Shot("kamera-ruhe");
        w.Timer.Set(TimeSpan.FromMinutes(25)); w.Timer.Toggle(); Shot("kamera-timer");
        w.ShowHud(NotchWindow.VolumeHud(64, false)); Shot("kamera-laut");
        w.Open(0); Settle();
        Check("Kamera: Reiter liegen unter der Aussparung", w.Tab0.TranslatePoint(default, w)!.Value.Y >= 32);
        Shot("kamera-offen");
        w.Open(NotchWindow.PageChat); Settle();
        Check("Kamera: auch die höchste Seite hat Platz", w.Full.TranslatePoint(new(0, w.Full.Bounds.Height), w)!.Value.Y <= w.Height);

        // Alle Symbole nebeneinander, oben aus der Schrift von Windows (falls vorhanden), unten selbst gezeichnet.
        const string codes = "\uE80F\uE8B7\uE8C8\uE916\uE713\uE8D6\uF8AC\uF8AD\uF8AE\uF5B0\uE768\uE769\uE711\uE710\uE721\uE896\uE73E\uE7BA\uE8BD\uE71A\uE74A\uE72E\uE785\uE706\uE945\uE74F\uE992\uE993\uE994\uE995\uE7F5\uE7F6\uE71B\uE8A5\uE74C\uE83F\uE850\uE855";
        Check("Symbole: jedes ist auch selbst gezeichnet da", codes.All(Icons.Has));
        var was = Icons.Drawn;
        foreach (var drawn in new[] { false, true })
        {
            Icons.Drawn = drawn;
            var all = new WrapPanel { Background = Brushes.Black };
            foreach (var c in codes) all.Children.Add(new Icon { Code = c.ToString(), FontSize = 24, Width = 40, Height = 40, Foreground = Brushes.White });
            Sheet(all, new(400, 160), 2, drawn ? "symbole-eigene" : "symbole-windows");
        }
        Icons.Drawn = was;
        return Task.CompletedTask;
    }

    /// <summary>Was Mac und Linux auslesen, geprüft an Beispielen. Im Ziel für Windows gibt es diese Teile nicht.</summary>
    Task Unix()
    {
#if !WINDOWS_APP
        Check("Linux: CPU-Zeiten", LinuxPlatform.ParseCpu("cpu  100 0 50 800 50 0 0 0 30 0\ncpu0 1 1 1 1") == (850UL, 1000UL));
        Check("Linux: Speicher", Math.Abs(LinuxPlatform.ParseMemory("MemTotal:       1000 kB\nMemFree:  10 kB\nMemAvailable:    250 kB\n") - 0.75) < 0.001);
        const string app = "[Desktop Entry]\nType=Application\nName=Files\nName[de]=Dateien\nIcon=nautilus\n[Desktop Action x]\nName=Neu\n";
        Check("Linux: App-Name in der Sprache der Notch", LinuxPlatform.ParseDesktop(app, "de") == ("Dateien", "nautilus") && LinuxPlatform.ParseDesktop(app, "fr") == ("Files", "nautilus"));
        Check("Linux: versteckte Einträge fehlen", LinuxPlatform.ParseDesktop(app.Replace("Icon=", "NoDisplay=true\nIcon="), "de") == null);
        const string sinks = "Sink #1\n\tName: hdmi\n\tDescription: HDMI\n\tMute: no\n\tVolume: front-left: 65536 / 100% / 0.00 dB\nSink #2\n\tName: usb\n\tDescription: Jabra Engage\n\tMute: yes\n\tVolume: front-left: 27525 /  42% / -22.60 dB\n\tBase Volume: 65536 / 100% / 0.00 dB\n";
        Check("Linux: Lautstärke des aktiven Geräts", LinuxVolume.Parse("usb", sinks) == new LinuxVolume.State(42, true, "usb", "Jabra Engage") && LinuxVolume.Parse("", "") == null);
#endif
        return Task.CompletedTask;
    }

    /// <summary>Fragt die installierten CLIs wirklich nach Limits und Sessions. Das kostet nichts vom Kontingent.</summary>
    async Task Clis()
    {
        foreach (var a in w.Chats)
        {
            if (!a.Installed) { _log.Add($"     {a.Name}: CLI nicht installiert, übersprungen"); continue; }
            await Task.WhenAll(a.RefreshLimits(TimeSpan.Zero), a.RefreshRuns());
            _log.Add($"     {a.Name}: 5 Std {a.Limits?.Session?.Used:P0}, Woche {a.Limits?.Week?.Used:P0}, Sessions {a.Runs.Count}, davon aktiv {a.Runs.Count(r => r.State != RunState.Idle)}");
            Check($"Limits: {a.Name} antwortet wirklich", a.Limits?.Session != null || a.Limits?.Week != null);
        }
    }

    async Task Live(string agent)
    {
        w.OpenChat(agent);
        var c = w.Chat;
        async Task Until(Func<bool> done, int seconds) { for (var i = 0; i < seconds * 10 && !done(); i++) await Task.Delay(100); }
        await c.SendAsync("Das Wort heisst Grüezi, gleich frage ich danach. Speichere nichts. Antworte nur mit: ok");
        await Until(() => !c.Busy, 60);
        await c.SendAsync("Welches Wort? Antworte nur mit dem Wort.");
        await Until(() => !c.Busy, 60);
        _log.Add("     " + string.Join(" | ", c.Messages.Select(x => $"{x.Role}: {x.Text}")));
        Check($"{c.Name} live: Gespräch mit Umlauten und Gedächtnis", c.Messages.Count == 4 && c.Messages[3].Text.Contains("Grüezi"));
        await c.SendAsync("Schreibe einen Aufsatz mit 800 Wörtern über Berge.");
        await Until(() => c.Status == "Schreibt …", 60);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await Task.WhenAny(c.StopAsync(), Until(() => !c.Busy, 10));
        Check($"{c.Name} live: Stoppen wirkt ({clock.ElapsedMilliseconds} ms)", !c.Busy && c.Messages[^1].Text == "Gestoppt." && c.SessionId != null);
        await c.SendAsync("Und welches Wort war es am Anfang? Nur das Wort.");
        await Until(() => !c.Busy, 60);
        Check($"{c.Name} live: nach dem Stoppen geht es weiter", c.Messages[^1].Text.Contains("Grüezi"));
        Shot($"18-{agent}-live");
        c.Dispose();
        c.Reset();
    }

    /// <summary>«--ton»: hört zwei Sekunden auf den echten Pegel und zeichnet die Welle Bild für Bild. Dazu muss Musik laufen.</summary>
    public static async void Sound(string folder)
    {
        Directory.CreateDirectory(folder);
        var wave = new Waveform { Width = 21, Height = 16 };
        double loudest = 0, highest = 0;
        wave.Measure(new(21, 16)); wave.Arrange(new(0, 0, 21, 16));
        using var sheet = new RenderTargetBitmap(new(1200, 96), new(384, 384));
        using (var dc = sheet.CreateDrawingContext())
        {
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, 300, 24));
            for (var i = 0; i < 60; i++)
            {
                var peak = Platform.Current.Peak();
                wave.Push(peak);
                (loudest, highest) = (Math.Max(loudest, peak), Math.Max(highest, wave.Highest));
                if (i % 6 == 5)
                {
                    using var shot = new RenderTargetBitmap(new(84, 64), new(384, 384));
                    shot.Render(wave);
                    dc.DrawImage(shot, new Rect(0, 0, 84, 64), new Rect(4 + i / 6 * 29, 4, 21, 16));
                }
                await Task.Delay(33);
            }
        }
        sheet.Save(Path.Combine(folder, "ton.png"), new PngBitmapEncoderOptions());
        File.WriteAllText(Path.Combine(folder, "ton.txt"), $"Lautester Pegel {loudest:0.0000}, höchster Balken {highest:0.00}");
        End(0);
    }
}
