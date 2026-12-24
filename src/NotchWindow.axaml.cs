using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using System.Diagnostics;

namespace Notch;

internal sealed partial class NotchWindow : Window
{
    internal const double LiveHeight = 34;
    static readonly double[] PageHeight = [220, 244, 336, 206, 336, 440, 312];

    readonly Settings _settings;
    static readonly Platform System_ = Platform.Current;
    static readonly Cursor Hand = new(StandardCursorType.Hand);
    static readonly IBrush DropIdle = Solid(0x4A, 0x4A, 0x4E);
    internal readonly MediaService Media = System_.Media;
    internal readonly Shelf Shelf;
    internal readonly ClipboardHistory Clips;
    internal readonly FocusTimer Timer;
    readonly Spring _w = new(120), _h = new(8);
    readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromMilliseconds(50) };
    readonly DispatcherTimer _wave = new() { Interval = TimeSpan.FromMilliseconds(33) };
    readonly Stopwatch _frame = new();

    /// <summary>Kameraaussparung am MacBook. Der Inhalt beginnt darunter.</summary>
    internal Size Cutout = System_.Cutout;
    PointerPressedEventArgs? _press;
    bool _open, _pinned, _hint, _ownDrag, _animating, _pressInside, _wasDown, _pasteMode, _hidden, _seeking, _shown;
    int _tab = -1, _ticks;
    long _insideSince, _outsideSince, _hintSince;
    (string Icon, string Text)? _toast;
    readonly DispatcherTimer _toastEnd = new();
    Point _dragStart;
    ShelfItem? _pressed;

    public NotchWindow(Settings settings)
    {
        _settings = settings;
        Lang.Use(settings.Language);
        Shelf = new(settings);
        Clips = new(settings);
        Timer = new(TimeSpan.FromMinutes(Math.Clamp(settings.FocusMinutes, 1, 180)));
        Anim.Enabled &= System_.Animations;
        InitializeComponent();
        System_.Prepare(this);
        if (OperatingSystem.IsLinux()) X11Properties.SetNetWmWindowType(this, Avalonia.Controls.Platform.X11NetWmWindowType.Dock);
        ApplyCutout();
        // Reihenfolge wie bei «Preview» in WPF: zuerst wir, dann das Textfeld oder die Liste.
        Search.AddHandler(KeyDownEvent, OnSearchKey, RoutingStrategies.Tunnel);
        ChatInput.AddHandler(KeyDownEvent, OnChatKey, RoutingStrategies.Tunnel);
        ShelfScroll.AddHandler(PointerWheelChangedEvent, OnShelfWheel, RoutingStrategies.Tunnel);

        ShelfList.ItemsSource = Shelf.Items;
        ClipList.ItemsSource = Clips.Items;
        Shelf.Items.CollectionChanged += (_, _) => RefreshShelf();
        Clips.Items.CollectionChanged += (_, _) => RefreshClips();
        Media.Changed += RefreshMedia;
        Media.TrackChanged += () => { if (_settings.ShowLive) Toast("", $"{Media.Title}  ·  {Media.Artist}".TrimEnd(' ', '·'), 3); };
        Timer.Changed += RefreshFocus;
        InitChat();
        InitWidgets();
        InitHud();
        InitSettings();
        Timer.Finished += () =>
        {
            System_.Beep();
            Toast("\uE73E", T("Zeit um. Gönn dir eine Pause."), 8);
        };

        foreach (var m in new[] { 5, 15, 25, 50 })
        {
            var b = new Button { Content = $"{m} min", Tag = m, Theme = ThemeOf("TextButton"), Margin = new(0, 0, 8, 0) };
            b.Click += (_, _) => { _settings.FocusMinutes = m; _settings.Save(); Timer.Set(TimeSpan.FromMinutes(m)); };
            Presets.Children.Add(b);
        }

        _toastEnd.Tick += (_, _) => { _toastEnd.Stop(); _toast = null; Layout_(); };
        _poll.Tick += (_, _) => Poll();
        _wave.Tick += (_, _) => LiveWave.Push(System_.Peak());
        AddHandler(DragDrop.DragEnterEvent, OnDrag);
        AddHandler(DragDrop.DragOverEvent, OnDrag);
        AddHandler(DragDrop.DropEvent, OnDrop);

        Tab0.IsChecked = true;
        Refresh();
        _w.Snap(); _h.Snap();
        DrawShape();
    }

    // ---------- Fenster ----------

    ControlTheme ThemeOf(string key) => (ControlTheme)this.FindResource(key)!;

    void ApplyCutout()
    {
        Height = 480 + Cutout.Height;
        Full.Margin = new(0, Cutout.Height, 0, 0);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        // Kommt nach dem Verstecken im Vollbild noch einmal.
        if (_shown || SelfTest.Running) return;
        _shown = true;
        System_.Attach(this);
        System_.ClipboardChanged += () => { if (Clipboard is { } c) _ = Clips.CaptureAsync(c); };
        System_.BrightnessChanged += OnBrightness;
        System_.HotkeyPressed += OnHotkey;
        Screens.Changed += OnDisplayChanged;
        Place();
        UpdateInputArea(false);
        UpdateVolumeKeys();
        _poll.Start();
        _ = Media.StartAsync();
    }

    protected override void OnClosed(EventArgs e)
    {
        _poll.Stop();
        Lang.Changed -= Relabel;
        if (_shown) System_.Detach();
        foreach (var c in Chats) c.Dispose();
        base.OnClosed(e);
    }

    void OnDisplayChanged(object? s, EventArgs e) => Dispatcher.UIThread.Post(Place, DispatcherPriority.Background);

    void Place()
    {
        if (System_.Cutout != Cutout) { Cutout = System_.Cutout; ApplyCutout(); Layout_(); }
        System_.Place(this);
        UpdateInputArea(false);
    }

    void OnHotkey(Hotkey key)
    {
        if (key != Hotkey.Clipboard) { ChangeVolume(key switch { Hotkey.VolumeUp => 1, Hotkey.VolumeDown => -1, _ => 0 }); return; }
        if (_open && _tab == 2) Close_();
        else { OpenPinned(2); _pasteMode = true; RefreshClips(); }
    }

    // ---------- Zustand ----------

    void Poll()
    {
        if (++_ticks % 10 == 0)
        {
            var full = System_.FullscreenApp;
            if (full != _hidden)
            {
                _hidden = full;
                if (full) { Close_(); Hide(); } else { Show(); Place(); Layout_(); }
                UpdateVolumeKeys();
            }
            if (!_hidden) System_.KeepOnTop();
            if (_open) RefreshClock();
            if (_open && _tab == 0 && _ticks % 20 == 0) RefreshWidgets();
        }
        SampleSystem();
        if (_ticks % 40 == 1) SampleAgents();
        if (_hidden || _ownDrag || _dialog) return;
        if (_open && _tab == 0 && Media.HasMedia && !_seeking) RefreshProgress();

        var (p, down) = System_.Pointer(this);
        var now = Environment.TickCount64;
        double cx = Width / 2, half = _w.Value / 2;
        var inside = p.Y >= -2 && p.Y <= _h.Value + 4 && Math.Abs(p.X - cx) <= half + 6;
        if (down && !_wasDown) _pressInside = inside;
        var pressed = down && !_wasDown;
        _wasDown = down;

        if (_open)
        {
            if (inside) { _pinned = false; _outsideSince = 0; }
            else if (_pinned || NeedsKeys) { if (pressed) Close_(); }
            else if (down && _pressInside) { }
            else
            {
                if (_outsideSince == 0) _outsideSince = now;
                if (now - _outsideSince > 380) Close_();
            }
            if (!inside || !down) DropFrame.Stroke = DropIdle;
            return;
        }

        // Kurz verweilen, damit Vorbeifahren auf dem Weg zu einem Tab nichts öffnet.
        if (inside && !down)
        {
            if (_insideSince == 0) _insideSince = now;
            if (now - _insideSince > 140) Open(HoverTab());
        }
        else _insideSince = 0;

        // Etwas wird in die Nähe gezogen: Zielfläche vergrössern.
        var near = down && !_pressInside && p.Y < 60 && Math.Abs(p.X - cx) < 240 && !System_.MovingWindow;
        if (!near) _hintSince = 0;
        else if (_hintSince == 0) _hintSince = now;
        var hint = near && now - _hintSince > 150;
        if (hint != _hint) { _hint = hint; Layout_(); }
    }

    public void OpenPinned(int tab) { if (_hidden) return; Open(tab); _pinned = true; }

    internal void Open(int tab)
    {
        _open = true; _hint = false; _outsideSince = _insideSince = 0;
        _pasteMode = false;
        Shelf.RemoveMissing();
        if (tab != _tab) Select(tab);
        ShowOpenHud();
        Refresh();
        UpdateTyping();
    }

    internal void Close_()
    {
        if (!_open) return;
        _open = _pinned = _pasteMode = false;
        EditMode(false);
        _insideSince = 0;
        UpdateTyping();
        Layout_();
    }

    void Toast(string icon, string text, double seconds)
    {
        _toast = (icon, text);
        _toastEnd.Stop();
        _toastEnd.Interval = TimeSpan.FromSeconds(seconds);
        _toastEnd.Start();
        Layout_();
    }

    /// <summary>Bestimmt aus dem Zustand Grösse und Inhalt der Notch.</summary>
    void Layout_()
    {
        var music = _settings.ShowLive && Media.HasMedia && Media.IsPlaying;
        var timer = _settings.ShowLive && Timer.Active;
        var (w, h) = Cutout == default ? (120.0, 8.0) : (Cutout.Width, Cutout.Height);
        var live = false;

        LiveCover.IsVisible = LiveIcon.IsVisible = LiveText.IsVisible = LiveTime.IsVisible = LiveWave.IsVisible = LiveBar.IsVisible = false;
        LiveIcon.Foreground = LiveTime.Foreground = Res("Amber");
        if (_hint)
        {
            (w, h, live) = (160, 44, true);
            ShowIcon("\uE896"); ShowText(T("Hier ablegen")); LiveText.Margin = new(42, 0, 14, 1);
        }
        else if (_hud is { } hud) (w, h, live) = (LayoutHud(hud), LiveHeight, true);
        else if (_toast is { } t)
        {
            ShowText(t.Text);
            LiveText.Margin = t.Icon == "" ? new(40, 0, 40, 1) : new(42, 0, 18, 1);
            LiveText.Measure(new(double.PositiveInfinity, LiveHeight));
            (w, h, live) = (Math.Clamp(Math.Ceiling(LiveText.DesiredSize.Width) + 2, 120, 460), LiveHeight, true);
            if (t.Icon != "") ShowIcon(t.Icon);
            else { LiveCover.IsVisible = true; LiveWave.IsVisible = true; }
        }
        else if (music || timer)
        {
            (w, h, live) = (music ? 184 : 124, LiveHeight, true);
            if (music) LiveCover.IsVisible = true;
            else ShowIcon(Timer.Running ? "\uE916" : "\uE769");
            if (timer) { LiveTime.Text = Timer.Text; LiveTime.IsVisible = true; }
            else LiveWave.IsVisible = true;
        }
        // Neben der Kamera ist nur Platz für Kleines links und rechts, alles mit Text rückt darunter.
        if (live && Cutout != default)
        {
            var beside = !_hint && _hud == null && _toast == null;
            Live.Margin = new(0, beside ? 0 : Cutout.Height, 0, 0);
            Live.Height = beside ? Cutout.Height : h;
            Live.Width = w = beside ? Cutout.Width + (timer ? 124 : 84) : Math.Max(w, Cutout.Width);
            h = beside ? Cutout.Height : h + Cutout.Height;
        }
        else { Live.Width = w; Live.Height = h; }

        if (_open) (w, h) = (640, (Full.Height = HeightOf(_tab)) + Cutout.Height);
        Fade(Live, live && !_open);
        Fade(Full, _open);
        if (LiveWave.IsVisible && !_open && !_hidden && Media.IsPlaying) _wave.Start(); else _wave.Stop();

        if (_w.Target == w && _h.Target == h) return;
        _w.Target = w; _h.Target = h;
        Animate();

        void ShowIcon(string g) { LiveIcon.Code = g; LiveIcon.IsVisible = true; }
        void ShowText(string s) { LiveText.Text = s; LiveText.IsVisible = true; }
    }

    double HeightOf(int tab) => tab == 2 && Clips.Items.Count < 4 ? 206 : PageHeight[tab];

    void Animate()
    {
        if (!Anim.Enabled || !IsVisible) { _w.Snap(); _h.Snap(); DrawShape(); UpdateInputArea(false); return; }
        UpdateInputArea(true);
        if (_animating) return;
        _animating = true;
        _frame.Restart();
        RequestAnimationFrame(OnFrame);
    }

    void OnFrame(TimeSpan _)
    {
        var dt = Math.Min(_frame.Elapsed.TotalSeconds, 0.04);
        _frame.Restart();
        var moving = _w.Step(dt) | _h.Step(dt);
        DrawShape();
        if (moving) { RequestAnimationFrame(OnFrame); return; }
        _animating = false;
        UpdateInputArea(false);
    }

    void DrawShape() => Clipped.Clip = Shape.Show(Width / 2, _w.Value, Math.Max(2, _h.Value));

    /// <summary>Klicks neben der Notch gehen an das Fenster darunter. Solange sie sich bewegt, zählt die grössere der beiden Flächen.</summary>
    void UpdateInputArea(bool moving)
    {
        if (!_shown) return;
        // Zugabe für die geschwungenen Ecken und das Überschwingen der Feder.
        double w = (moving ? Math.Max(_w.Value, _w.Target) : _w.Target) + 48, h = (moving ? Math.Max(_h.Value, _h.Target) : _h.Target) + (moving ? 12 : 2);
        System_.SetInputArea(this, new Rect((Width - w) / 2, 0, w, h));
    }

    void Fade(Control el, bool show)
    {
        if (show) el.IsVisible = true;
        if (Equals(el.Tag, show)) return;
        el.Tag = show;
        Anim.Run(this, el, "fade", el.Opacity, show ? 1 : 0, show ? 200 : 90, v => el.Opacity = v, show ? 70 : 0, x => x, () => { if (Equals(el.Tag, false)) el.IsVisible = false; });
    }

    /// <summary>Unsichtbar, behält aber seinen Platz.</summary>
    static void Conceal(Control el, bool hide) { el.Opacity = hide ? 0 : 1; el.IsHitTestVisible = !hide; }

    // ---------- Anzeige ----------

    public void Refresh() { RefreshClock(); RefreshMedia(); RefreshShelf(); RefreshClips(); RefreshFocus(); RefreshWidgets(); RefreshChat(); }

    void OnTab(object? s, RoutedEventArgs e) { if (s is RadioButton { IsChecked: true }) Select(s == Tab1 ? 1 : s == Tab2 ? 2 : s == Tab3 ? 3 : 0); }

    internal void Select(int tab)
    {
        if (_tab == tab) return;
        _tab = tab;
        RadioButton[] tabs = [Tab0, Tab1, Tab2, Tab3];
        for (var i = 0; i < tabs.Length; i++) tabs[i].IsChecked = i == tab;
        Control[] pages = [Page0, Page1, Page2, Page3, Page4, Page5, Page6];
        for (var i = 0; i < pages.Length; i++) pages[i].IsVisible = i == tab;
        var page = pages[tab];
        Anim.Run(this, page, "fade", 0, 1, 160, v => page.Opacity = v, ease: x => x);
        if (tab != 0 && tab != PagePicker) EditMode(false);
        Gear.Foreground = Res(tab == PageSettings ? "Ink" : "Muted");
        ShowEdit();
        if (_open) UpdateTyping();
        Layout_();
    }

    void RefreshClock()
    {
        var now = DateTime.Now;
        Clock.Text = now.ToString(Lang.Code == "de" ? "ddd d. MMM  HH:mm" : "ddd d MMM  HH:mm", Lang.Culture);
        Battery.Refresh();
    }

    void RefreshMedia()
    {
        var m = Media;
        var accent = new SolidColorBrush(m.Accent);
        ProgressFill.Background = accent;
        LiveWave.Fill = accent;
        SongTitle.Text = m.HasMedia ? m.Title : T("Gerade läuft nichts");
        SongTitle.TextWrapping = TextWrapping.NoWrap;
        SongArtist.Text = m.HasMedia ? m.Artist : T("Starte Musik in Spotify oder im Browser.");
        SongArtist.TextWrapping = m.HasMedia ? TextWrapping.NoWrap : TextWrapping.Wrap;
        Conceal(Controls, !m.HasMedia);
        PlayButton.Content = m.IsPlaying ? "\uF8AE" : "\uF5B0";
        Progress.Cursor = m.CanSeek ? Hand : null;
        IBrush? cover = m.Cover != null ? new ImageBrush(m.Cover) { Stretch = Stretch.UniformToFill } : null;
        Cover.Background = cover ?? Res("Raised");
        LiveCover.Background = cover ?? Res("Hover");
        CoverEmpty.IsVisible = cover == null;
        RefreshProgress();
        Layout_();
    }

    void RefreshProgress()
    {
        var known = Media.Duration > TimeSpan.Zero;
        Conceal(Progress, !known);
        TimeNow.Text = known ? Format(Media.Position) : "";
        TimeEnd.Text = known ? Format(Media.Duration) : "";
        ProgressFill.Width = known ? Progress.Bounds.Width * Math.Clamp(Media.Position / Media.Duration, 0, 1) : 0;
    }

    static string Format(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    void RefreshShelf()
    {
        var n = Shelf.Items.Count;
        var sel = Shelf.Items.Count(i => i.Selected);
        ShelfEmpty.IsVisible = n == 0;
        ShelfScroll.IsVisible = ShelfActions.IsVisible = n > 0;
        ShelfInfo.Text = sel > 0 ? T("{0} von {1} ausgewählt", sel, n) : n == 1 ? T("1 Datei") : T("{0} Dateien", n);
        Tab1.Content = n == 0 ? T("Ablage") : T("Ablage  {0}", n);
    }

    void RefreshClips()
    {
        var any = Clips.Items.Count > 0;
        ClipEmpty.IsVisible = !any;
        ClipScroll.IsVisible = ClipActions.IsVisible = any;
        ClipEmptyTitle.Text = _settings.RecordClipboard ? T("Noch nichts kopiert") : T("Aufzeichnung ist aus");
        ClipEmptyText.Text = _settings.RecordClipboard ? T("Was du kopierst, erscheint hier, bis du Notch beendest.") : T("Einschalten kannst du sie in den Einstellungen.");
        ClipHint.Text = _pasteMode ? T("Klick fügt direkt ein") : T("Klick kopiert  ·  {0} öffnet diese Liste", System_.ClipboardKeys);
        Layout_();
    }

    void RefreshFocus()
    {
        FocusTime.Text = Timer.Text;
        FocusToggle.Content = Timer.Running ? T("Pause") : Timer.Active ? T("Weiter") : T("Starten");
        FocusReset.IsVisible = Timer.Active;
        FocusFill.Width = 592 * Math.Clamp(1 - Timer.Left / Timer.Total, 0, 1);
        foreach (var b in Presets.Children.OfType<Button>())
            b.Background = Res((int)b.Tag! == (int)Timer.Total.TotalMinutes ? "Hover" : "Raised");
        RefreshFocusTile();
        Layout_();
    }

    // ---------- Musik ----------

    void OnPlayPause(object? s, RoutedEventArgs e) => Media.PlayPause();
    void OnNext(object? s, RoutedEventArgs e) => Media.Next();
    void OnPrevious(object? s, RoutedEventArgs e) => Media.Previous();

    void OnSeekDown(object? s, PointerPressedEventArgs e)
    {
        if (!Media.CanSeek || !e.Properties.IsLeftButtonPressed) return;
        _seeking = true;
        e.Pointer.Capture(Progress);
        OnSeekMove(s, e);
    }

    double SeekRatio(PointerEventArgs e) => Math.Clamp(e.GetPosition(Progress).X / Progress.Bounds.Width, 0, 1);

    void OnSeekMove(object? s, PointerEventArgs e)
    {
        if (!_seeking) return;
        ProgressFill.Width = SeekRatio(e) * Progress.Bounds.Width;
        TimeNow.Text = Format(Media.Duration * SeekRatio(e));
    }

    void OnSeekUp(object? s, PointerReleasedEventArgs e)
    {
        if (!_seeking) return;
        _seeking = false;
        e.Pointer.Capture(null);
        Media.Seek(Media.Duration * SeekRatio(e));
    }

    // ---------- Ablage ----------

    void OnDrag(object? s, DragEventArgs e)
    {
        var ok = !_ownDrag && e.DataTransfer.Contains(DataFormat.File);
        // Nur «Kopieren» anbieten: Bei «Verschieben» würde der Explorer das Original löschen.
        e.DragEffects = ok && e.DragEffects.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy
            : ok && e.DragEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
        if (!ok) return;
        if (!_open || _tab != 1) Open(1);
        DropFrame.Stroke = Res("Amber");
    }

    void OnDrop(object? s, DragEventArgs e)
    {
        OnDrag(s, e);
        if (e.DragEffects != DragDropEffects.None && e.DataTransfer.TryGetFiles() is { } files) AddFiles(files.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray());
    }

    internal void AddFiles(string[] files)
    {
        Shelf.Add(files);
        Dispatcher.UIThread.Post(() => ShelfScroll.Offset = new(ShelfScroll.Extent.Width, 0), DispatcherPriority.Loaded);
    }

    static T Of<T>(object? s) => (T)((Control)s!).DataContext!;

    void OnTileDown(object? s, PointerPressedEventArgs e)
    {
        if (!e.Properties.IsLeftButtonPressed) return;
        (_pressed, _press, _dragStart) = (Of<ShelfItem>(s), e, e.GetPosition(this));
        if (e.ClickCount != 2) return;
        _pressed = null;
        System_.Open(Of<ShelfItem>(s).FullPath);
    }

    async void OnTileMove(object? s, PointerEventArgs e)
    {
        if (_pressed == null || _press == null || !e.Properties.IsLeftButtonPressed) return;
        var d = e.GetPosition(this) - _dragStart;
        if (Math.Abs(d.X) < 5 && Math.Abs(d.Y) < 5) return;
        var (item, press) = (_pressed, _press);
        (_pressed, _press) = (null, null);
        var files = (item.Selected ? Shelf.Items.Where(i => i.Selected) : [item]).Where(i => i.Exists).Select(i => i.FullPath).ToArray();
        if (files.Length == 0) { Shelf.RemoveMissing(); return; }
        _ownDrag = true;
        try
        {
            var data = new DataTransfer();
            await ClipItem.AddFiles(data, StorageProvider, files);
            await DragDrop.DoDragDropAsync(press, data, DragDropEffects.Copy);
        }
        catch (Exception x) { Log.Write("Datei herausziehen", x); }
        finally { _ownDrag = false; }
    }

    void OnTileUp(object? s, PointerReleasedEventArgs e)
    {
        if (_pressed == null) return;
        _pressed.Selected = !_pressed.Selected;
        _pressed = null;
        RefreshShelf();
    }

    void OnTileRemove(object? s, RoutedEventArgs e) => Shelf.Items.Remove(Of<ShelfItem>(s));
    void OnShelfClear(object? s, RoutedEventArgs e) => Shelf.Items.Clear();
    void OnShelfWheel(object? s, PointerWheelEventArgs e) { ShelfScroll.Offset = new(ShelfScroll.Offset.X - (e.Delta.Y + e.Delta.X) * 120, 0); e.Handled = true; }

    async void OnShelfCopy(object? s, RoutedEventArgs e)
    {
        Shelf.RemoveMissing();
        var files = Shelf.Targets().Select(i => i.FullPath).ToArray();
        if (files.Length > 0) ShelfInfo.Text = await Copy(new ClipItem { Files = files }) ? T("Kopiert") : T("Zwischenablage ist gerade belegt");
    }

    async Task<bool> Copy(ClipItem item) => Clipboard is { } c && await ClipboardHistory.CopyAsync(c, await item.ToDataAsync(StorageProvider));

    async void OnZip(object? s, RoutedEventArgs e) => await ZipSelection();

    internal async Task ZipSelection()
    {
        Shelf.RemoveMissing();
        var files = Shelf.Targets().Select(i => i.FullPath).ToArray();
        if (files.Length == 0) return;
        ZipButton.IsEnabled = false;
        ShelfInfo.Text = T("Wird gepackt …");
        try { AddFiles([await Shelf.ZipAsync(files)]); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            Log.Write("ZIP", x);
            ShelfInfo.Text = T("Packen fehlgeschlagen. Ist eine Datei noch geöffnet?");
        }
        finally { ZipButton.IsEnabled = true; }
    }

    // ---------- Zwischenablage ----------

    async void OnClipClick(object? s, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left || !Over(s, e)) return;
        var paste = _pasteMode;
        if (!await Copy(Of<ClipItem>(s))) { ClipHint.Text = T("Zwischenablage ist gerade belegt"); return; }
        if (!paste) { ClipHint.Text = T("Kopiert"); return; }
        Close_();
        // Die Notch hatte nie den Fokus, also landet Strg+V in der App davor.
        await Task.Delay(60);
        System_.SendPaste();
    }

    /// <summary>Avalonia meldet das Loslassen auch, wenn die Maus inzwischen woanders ist.</summary>
    static bool Over(object? s, PointerEventArgs e) => s is Control c && new Rect(c.Bounds.Size).Contains(e.GetPosition(c));

    void OnClipRemove(object? s, RoutedEventArgs e) { Clips.Items.Remove(Of<ClipItem>(s)); e.Handled = true; }
    void OnClipClear(object? s, RoutedEventArgs e) => Clips.Items.Clear();

    // ---------- Fokus ----------

    void OnFocusToggle(object? s, RoutedEventArgs e) => Timer.Toggle();
    void OnFocusReset(object? s, RoutedEventArgs e) => Timer.Reset();

    // ---------- Nur für den Selbsttest ----------

    internal void SettleForTest()
    {
        _w.Snap(); _h.Snap(); DrawShape();
        Live.Opacity = _open ? 0 : 1;
        Full.Opacity = _open ? 1 : 0;
    }
    internal void HintForTest(bool on) { _hint = on; Layout_(); }
    internal void ToastForTest(string t) => Toast("", t, 60);
    internal void CutoutForTest(Size size) { Cutout = size; ApplyCutout(); Layout_(); }
    internal Waveform WaveForTest => LiveWave;
}
