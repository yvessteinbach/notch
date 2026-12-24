using System.IO.Compression;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Notch;

/// <summary>«Notch.exe --selftest ORDNER»: prüft die Logik und rendert jeden Zustand als PNG, ohne Fenster.</summary>
internal static class SelfTest
{
    public static async void Run(string folder, string[] live)
    {
        var log = new List<string>();
        var failed = 0;
        void Check(string what, bool ok) { log.Add($"{(ok ? "OK  " : "FAIL")} {what}"); if (!ok) failed++; }
        folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(folder);
        try
        {
            Settings.Folder = Path.Combine(folder, "state");
            var data = Path.Combine(folder, "data");
            if (Directory.Exists(data)) Directory.Delete(data, true);
            if (Directory.Exists(Settings.Folder)) Directory.Delete(Settings.Folder, true);
            Directory.CreateDirectory(Path.Combine(data, "Fotos", "leer"));
            Directory.CreateDirectory(Path.Combine(data, "b"));
            var a = Path.Combine(data, "Offerte.txt"); File.WriteAllText(a, "eins");
            var a2 = Path.Combine(data, "b", "Offerte.txt"); File.WriteAllText(a2, "zwei");
            File.WriteAllText(Path.Combine(data, "Fotos", "x.txt"), "drei");
            var pic = Path.Combine(data, "Wallpaper.png");
            var cover = Art();
            using (var f = File.Create(pic)) { var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(cover)); enc.Save(f); }

            new Settings { Language = "de" }.Save();
            var w = new NotchWindow(Settings.Load());
            var stage = (FrameworkElement)w.Content;
            void Shot(string name)
            {
                w.SettleForTest();
                w.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                stage.Measure(new(760, 480)); stage.Arrange(new(0, 0, 760, 480)); stage.UpdateLayout();
                w.SettleForTest();
                w.Refresh(); w.SettleForTest(); stage.UpdateLayout();
                var v = new DrawingVisual();
                using (var dc = v.RenderOpen())
                {
                    dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x6C, 0x86, 0xA8), Color.FromRgb(0xC9, 0xB8, 0xA6), 30), null, new(0, 0, 760, 480));
                    dc.DrawRectangle(new VisualBrush(stage) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new(0, 0, 760, 480) }, null, new(0, 0, 760, 480));
                }
                var bmp = new RenderTargetBitmap(1520, 960, 192, 192, PixelFormats.Pbgra32);
                bmp.Render(v);
                using var f = File.Create(Path.Combine(folder, name + ".png"));
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp)); enc.Save(f);
            }

            // Ablage
            Shot("01-ruhe");
            var (mk, accent) = (w.Media, w.Media.Accent);
            (mk.HasMedia, mk.IsPlaying, mk.Cover, mk.Accent) = (true, true, cover, MediaService.AccentOf(cover));
            for (var i = 0; i < 12; i++) w.WaveForTest.Push(0.6);
            Shot("01b-musik-klein");
            (mk.HasMedia, mk.IsPlaying, mk.Cover, mk.Accent) = (false, false, null, accent);
            w.Open(0); Shot("02-start-leer");
            w.Open(1); Shot("03-ablage-leer");
            w.AddFiles([a, a2, Path.Combine(data, "Fotos"), pic, a, Path.Combine(data, "gibtsnicht")]);
            Check("Ablage: Duplikate und fehlende Dateien ignoriert", w.Shelf.Items.Count == 4);
            await Task.Delay(1200);
            Check("Ablage: Vorschaubilder geladen", w.Shelf.Items.All(i => i.Icon != null));
            await w.ZipSelection();
            var zipPath = Path.Combine(data, "Archiv.zip");
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                var names = zip.Entries.Select(x => x.FullName).ToHashSet();
                Check("ZIP: gleichnamige Dateien und Ordner enthalten", names.IsSupersetOf(["Offerte.txt", "Offerte (2).txt", "Fotos/x.txt", "Wallpaper.png"]));
            }
            Check("ZIP: landet in der Ablage", w.Shelf.Items.Any(i => i.FullPath == zipPath));
            Check("ZIP: überschreibt nie", Shelf.Unique(zipPath).EndsWith("Archiv (2).zip"));
            Check("Ablage: überlebt Neustart", new Shelf(Settings.Load()).Items.Count == 5);
            w.Shelf.Items[1].Selected = true;
            await Task.Delay(1500);
            Check("ZIP: Symbol geladen", w.Shelf.Items.All(i => i.Icon != null));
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
            var secret = new System.Windows.DataObject(); secret.SetText("x"); secret.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
            var secret2 = new System.Windows.DataObject(); secret2.SetText("x"); secret2.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4]));
            var plain = new System.Windows.DataObject(); plain.SetText("x");
            Check("Verlauf: Passwortmanager werden übersprungen", ClipboardHistory.IsPrivate(secret) && ClipboardHistory.IsPrivate(secret2) && !ClipboardHistory.IsPrivate(plain));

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
            var states = new System.Windows.Controls.StackPanel { Background = Brushes.Black };
            foreach (var (level, saver, plugged) in new[] { (1, false, false), (0.6, false, false), (0.2, true, false), (0.09, true, false), (0.02, false, false), (1, false, true), (0.4, false, true), (0.2, true, true), (0.05, false, true) })
            {
                var icon = new BatteryIcon { Width = 27, Height = 13, Margin = new(6, 4, 6, 4) };
                icon.Show(level, saver, plugged);
                states.Children.Add(icon);
            }
            states.Measure(new(39, 189)); states.Arrange(new(0, 0, 39, 189));
            var sheet = new RenderTargetBitmap(39 * 4, 189 * 4, 384, 384, PixelFormats.Pbgra32);
            sheet.Render(states);
            using (var f = File.Create(Path.Combine(folder, "akku.png"))) { var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(sheet)); enc.Save(f); }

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
            Check("Auswahl: Apps gefunden, keine Weblinks", w.PickerList.Children.Count > 10 && !AppEntry.IsApp("https://nodejs.org/", "Node.js website"));
            Check("Auswahl: Widgets und Apps getrennt", w.PickerWidgets.Children.Count == 4
                && w.PickerWidgets.Children.Cast<FrameworkElement>().All(x => Widgets.AppOf((string)x.Tag) == null)
                && w.PickerList.Children.Cast<FrameworkElement>().All(x => Widgets.AppOf((string)x.Tag) != null));
            Shot("14-auswahl");
            w.Search.Text = "akku"; await w.FillPicker();
            Check("Auswahl: leere Gruppe ohne Titel", w.PickerWidgets.Children.Count + w.PickerList.Children.Count > 0
                && (w.PickerWidgetsHead.Visibility == Visibility.Visible) == (w.PickerWidgets.Children.Count > 0)
                && (w.PickerAppsHead.Visibility == Visibility.Visible) == (w.PickerList.Children.Count > 0));
            Shot("14b-auswahl-suche");
            w.Search.Text = ""; await w.FillPicker();
            w.SetWidget(2, "focus"); w.SetWidget(3, "battery");
            var app = w.PickerList.Children.Cast<FrameworkElement>().Select(x => (string)x.Tag).First(x => Widgets.AppOf(x) != null);
            w.SetWidget(5, app);
            Check("Auswahl: App landet im Raster", Settings.Load().Widgets[5] == app);
            await Task.Delay(500);
            w.Open(0); Shot("15-raster-voll");
            w.SetWidget(5, "");

            // Grössen
            string Map(Board b) => string.Join(" ", b.Items.OrderBy(i => i.At.Slot).Select(i => $"{i.Id}:{i.At.Slot}:{i.At.W}x{i.At.H}"));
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
            var soon = DateTimeOffset.Now.AddHours(2);
            w.Chats[0].Limits = new(new(0.35, soon), new(0.78, soon.AddDays(2))); w.Chats[0].Runs = [new("1", "Notch-Widgets", RunState.Busy), new("2", "Website", RunState.Busy), new("3", "Alt", RunState.Idle)];
            w.Chats[1].Limits = new(new(0.1, soon), new(0.93, soon.AddDays(3))); w.Chats[1].Runs = [new("1", "Offerte", RunState.Waiting)];
            void Only(string id, int wide, int high) { for (var i = 0; i < 6; i++) w.SetWidget(i, ""); w.SetWidget(0, id); w.PlaceWidget(id, new(0, 0, wide, high)); }
            w.Open(0);
            foreach (var id in new[] { "claude", "chatgpt", "volume", "date", "focus", "battery", "system", app })
                foreach (var (wide2, high) in new[] { (2, 1), (3, 1), (1, 2), (2, 2), (3, 2) })
                {
                    Only(id, wide2, high);
                    await Task.Delay(id == app ? 100 : 10);
                    Shot($"groesse-{(id == app ? "app" : id)}-{wide2}x{high}");
                }
            Check("Grösse: überlebt Neustart", Settings.Load() is var again && Map(Board.Load(again.Widgets, again.WidgetSizes)) == app + ":0:3x2");
            for (var i = 0; i < 6; i++) w.SetWidget(i, "");
            foreach (var (slot, id) in new[] { (0, "claude"), (1, "date"), (2, "focus"), (3, "battery"), (4, "system") }) w.SetWidget(slot, id);

            // Vergrössern mit der Maus, ohne echte Maus
            string Now() => string.Join(" ", w.WidgetGrid.Children.Cast<FrameworkElement>().Where(x => (string)x.ToolTip != "Widget hinzufügen")
                .Select(x => $"{x.ToolTip}:{System.Windows.Controls.Canvas.GetLeft(x)},{System.Windows.Controls.Canvas.GetTop(x)},{x.Width}x{x.Height}").Order());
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
            void HoverAll() { foreach (FrameworkElement x in w.WidgetGrid.Children) x.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = System.Windows.Input.Mouse.MouseEnterEvent }); }
            int Tools() => w.WidgetGrid.Children.OfType<System.Windows.Controls.Grid>().SelectMany(x => x.Children.Cast<UIElement>())
                .Count(x => x is System.Windows.Controls.Button or System.Windows.Controls.Canvas && x.Visibility == Visibility.Visible);
            Shot("20-griffe");
            Check("Bearbeiten: Kreuz und Griff an jedem Widget", Tools() == 6 && w.EditDone.Visibility == Visibility.Visible);
            w.Open(4); w.Open(0);
            Check("Bearbeiten: bleibt nach der Auswahl an", Tools() == 6);
            w.EditMode(false); HoverAll(); Shot("22-ohne-bearbeiten");
            Check("Bearbeiten: sonst auch beim Darüberfahren nichts", Tools() == 0 && w.EditDone.Visibility != Visibility.Visible);
            w.EditMode(true); w.Close_(); w.Open(0);
            Check("Bearbeiten: Schliessen beendet es", Tools() == 0);
            w.EditMode(true);
            w.SetWidget(4, "focus"); w.SetWidget(5, "battery"); Shot("21-griffe-unten"); w.EditMode(false);
            w.SetWidget(4, ""); w.SetWidget(5, "");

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
            foreach (var a1 in w.Chats)
            {
                await a1.RefreshLimits(TimeSpan.Zero); await a1.RefreshRuns();
                log.Add($"     {a1.Name}: 5 Std {a1.Limits?.Session?.Used:P0}, Woche {a1.Limits?.Week?.Used:P0}, Sessions {a1.Runs.Count}, davon aktiv {a1.Runs.Count(r => r.State != RunState.Idle)}");
                Check($"Limits: {a1.Name} antwortet wirklich", a1.Limits?.Session != null || a1.Limits?.Week != null);
            }
            w.SetWidget(0, ""); w.SetWidget(1, "");
            foreach (var (slot, id) in new[] { (0, "claude"), (1, "date"), (3, "system") }) w.SetWidget(slot, id);

            // System-Anzeigen
            w.Close_();
            foreach (var (name, hud) in new (string, NotchWindow.Hud)[]
            {
                ("laut", NotchWindow.VolumeHud(64, false)), ("voll", NotchWindow.VolumeHud(100, false)), ("stumm", NotchWindow.VolumeHud(30, true)),
                ("hell", new("\uE706", "Helligkeit", "80", 0.8)), ("laedt", NotchWindow.PowerHud(false, true, 82, 82)!), ("akkubetrieb", NotchWindow.PowerHud(true, false, 82, 82)!),
                ("leer", NotchWindow.PowerHud(false, false, 21, 20)!), ("caps", new("\uE72E", "Feststelltaste", "Ein")), ("geraet", new("\uE7F6", "WH-1000XM4", "38 %"))
            }) { w.ShowHud(hud); Shot("hud-" + name); }
            w.Open(0); w.ShowHud(NotchWindow.VolumeHud(64, false)); Shot("hud-offen");
            Check("HUD: offen anstelle der Uhr", w.HudOpen.Visibility == Visibility.Visible && w.Status.Visibility != Visibility.Visible);
            w.ShowHud(NotchWindow.PowerHud(false, true, 82, 82)!); Shot("hud-offen-laedt");
            await Task.Delay(2900);
            Check("HUD: verschwindet von selbst", w.HudOpen.Visibility != Visibility.Visible && w.Status.Visibility == Visibility.Visible);
            Check("HUD: Akku meldet sich nur bei Wechsel und an den Schwellen", NotchWindow.PowerHud(false, false, 20, 19) == null && NotchWindow.PowerHud(true, true, 80, 81) == null
                && NotchWindow.PowerHud(false, false, 11, 9)?.Text == "Akku fast leer" && NotchWindow.PowerHud(true, true, 99, 100)?.Text == "Vollgeladen");
            Check("Lautstärke: Zweierschritte wie Windows", Volume.Next(50, 1) == 52 && Volume.Next(51, 1) == 52 && Volume.Next(51, -1) == 50 && Volume.Next(50, -1) == 48 && Volume.Next(100, 1) == 100 && Volume.Next(0, -1) == 0);
            Check("Lautstärke: Gerätename", Volume.Friendly("Lautsprecher", "Realtek(R) Audio") == "Lautsprecher" && Volume.Friendly("Kopfhörer", "WH-1000XM4") == "WH-1000XM4");
            log.Add($"     Gerät: {w.Volume.Device}, {w.Volume.Percent} %, stumm: {w.Volume.Muted}");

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

            // Sprache: jede Seite auf Englisch, dabei fällt jeder Text ohne Übersetzung auf
            w.Open(NotchWindow.PageSettings); Shot("25-einstellungen");
            Check("Sprache: beginnt auf Deutsch", (string)w.Tab0.Content == "Start" && w.SettingsList.Children.Count == 6);
            w.SetLanguage("en");
            await Task.Delay(100);
            Shot("en-einstellungen");
            Check("Sprache: wechselt sofort und wird gespeichert", (string)w.Tab0.Content == "Home" && Settings.Load().Language == "en"
                && w.SettingsList.Children[0] is System.Windows.Controls.Grid first && first.Children[0] is System.Windows.Controls.TextBlock { Text: "Language" });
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
            Check("Sprache: zurück auf Deutsch", (string)w.Tab0.Content == "Start" && Widgets.NameOf("volume") == "Lautstärke");

            foreach (var agent in live)
            {
                w.OpenChat(agent);
                c = w.Chat;
                async Task Until(Func<bool> done, int seconds) { for (var i = 0; i < seconds * 10 && !done(); i++) await Task.Delay(100); }
                await c.SendAsync("Das Wort heisst Grüezi, gleich frage ich danach. Speichere nichts. Antworte nur mit: ok");
                await Until(() => !c.Busy, 60);
                await c.SendAsync("Welches Wort? Antworte nur mit dem Wort.");
                await Until(() => !c.Busy, 60);
                log.Add("     " + string.Join(" | ", c.Messages.Select(x => $"{x.Role}: {x.Text}")));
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
        }
        catch (Exception e) { log.Add("FAIL " + e); failed++; }
        File.WriteAllLines(Path.Combine(folder, "result.txt"), log);
        System.Windows.Application.Current.Shutdown(failed);
    }

    /// <summary>«--ton»: hört zwei Sekunden auf den echten Pegel und zeichnet die Welle Bild für Bild. Dazu muss Musik laufen.</summary>
    public static async void Sound(string folder)
    {
        Directory.CreateDirectory(folder);
        var (meter, wave, sheet) = (new AudioMeter(), new Waveform { Width = 21, Height = 16 }, new DrawingVisual());
        double loudest = 0, highest = 0;
        wave.Measure(new(21, 16)); wave.Arrange(new(0, 0, 21, 16));
        using (var dc = sheet.RenderOpen())
        {
            dc.DrawRectangle(Brushes.Black, null, new(0, 0, 300, 24));
            for (var i = 0; i < 60; i++)
            {
                var peak = meter.Peak();
                wave.Push(peak);
                (loudest, highest) = (Math.Max(loudest, peak), Math.Max(highest, wave.Highest));
                if (i % 6 == 5)
                {
                    wave.UpdateLayout();
                    var shot = new RenderTargetBitmap(84, 64, 384, 384, PixelFormats.Pbgra32);
                    shot.Render(wave);
                    dc.DrawImage(shot, new(4 + i / 6 * 29, 4, 21, 16));
                }
                await Task.Delay(33);
            }
        }
        var bmp = new RenderTargetBitmap(1200, 96, 384, 384, PixelFormats.Pbgra32);
        bmp.Render(sheet);
        using (var f = File.Create(Path.Combine(folder, "ton.png"))) { var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp)); enc.Save(f); }
        File.WriteAllText(Path.Combine(folder, "ton.txt"), $"Lautester Pegel {loudest:0.0000}, höchster Balken {highest:0.00}");
        System.Windows.Application.Current.Shutdown();
    }

    static BitmapSource Art()
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x1B, 0x2A, 0x6B), Color.FromRgb(0xE8, 0x5D, 0x4A), 60), null, new(0, 0, 300, 300));
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x7A)), null, new(190, 120), 60, 60);
        }
        var b = new RenderTargetBitmap(300, 300, 96, 96, PixelFormats.Pbgra32);
        b.Render(v); b.Freeze();
        return b;
    }
}
