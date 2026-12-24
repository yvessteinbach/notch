using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using Button = System.Windows.Controls.Button;
using RadioButton = System.Windows.Controls.RadioButton;
using DataFormats = System.Windows.DataFormats;
using DataObject = System.Windows.DataObject;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace Notch;

public partial class NotchWindow : Window
{
    const int HotkeyClip = 1;
    internal const double LiveHeight = 34;
    static readonly double[] PageHeight = [220, 244, 336, 206, 336, 440, 312];

    readonly Settings _settings;
    internal readonly MediaService Media;
    internal readonly Shelf Shelf;
    internal readonly ClipboardHistory Clips;
    internal readonly FocusTimer Timer;
    readonly AudioMeter _meter = new();
    readonly Spring _w = new(120), _h = new(8);
    readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromMilliseconds(50) };
    readonly DispatcherTimer _wave = new() { Interval = TimeSpan.FromMilliseconds(33) };
    readonly Stopwatch _frame = new();

    IntPtr _hwnd;
    HwndSource? _source;
    bool _open, _pinned, _hint, _ownDrag, _animating, _pressInside, _wasDown, _pasteMode, _hidden, _seeking;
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
        Media = new(Dispatcher);
        Shelf = new(settings);
        Clips = new(settings);
        Timer = new(TimeSpan.FromMinutes(Math.Clamp(settings.FocusMinutes, 1, 180)));
        InitializeComponent();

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
            System.Media.SystemSounds.Exclamation.Play();
            Toast("\uE73E", T("Zeit um. Gönn dir eine Pause."), 8);
        };

        foreach (var m in new[] { 5, 15, 25, 50 })
        {
            var b = new Button { Content = $"{m} min", Tag = m, Style = (Style)FindResource("TextButton"), Margin = new(0, 0, 8, 0) };
            b.Click += (_, _) => { _settings.FocusMinutes = m; _settings.Save(); Timer.Set(TimeSpan.FromMinutes(m)); };
            Presets.Children.Add(b);
        }

        _toastEnd.Tick += (_, _) => { _toastEnd.Stop(); _toast = null; Layout_(); };
        _poll.Tick += (_, _) => Poll();
        _wave.Tick += (_, _) => LiveWave.Push(_meter.Peak());
        DragEnter += OnDrag;
        DragOver += OnDrag;
        Drop += OnDrop;

        Tab0.IsChecked = true;
        Refresh();
        _w.Snap(); _h.Snap();
        DrawShape();
    }

    // ---------- Fenster ----------

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _source = (HwndSource)PresentationSource.FromVisual(this);
        _hwnd = _source.Handle;
        _source.AddHook(Hook);
        Native.MakeOverlay(_hwnd);
        Native.AddClipboardFormatListener(_hwnd);
        if (!Native.RegisterHotKey(_hwnd, HotkeyClip, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, 0x56))
            Log.Write("Tastenkürzel Strg+Alt+V ist bereits belegt", new InvalidOperationException());
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        Place();
        WatchSystem();
        _poll.Start();
        _ = Media.StartAsync();
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        Lang.Changed -= Relabel;
        Native.RemoveClipboardFormatListener(_hwnd);
        Native.UnregisterHotKey(_hwnd, HotkeyClip);
        UnwatchSystem();
        foreach (var c in Chats) c.Dispose();
        base.OnClosed(e);
    }

    void OnDisplayChanged(object? s, EventArgs e) => Dispatcher.InvokeAsync(Place, DispatcherPriority.Background);

    void Place()
    {
        Left = Math.Round((SystemParameters.PrimaryScreenWidth - Width) / 2);
        Top = 0;
    }

    IntPtr Hook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
    {
        switch (msg)
        {
            case Native.WM_MOUSEACTIVATE when !_typing:
                handled = true;
                return Native.MA_NOACTIVATE;
            case Native.WM_CLIPBOARDUPDATE:
                _ = Clips.CaptureAsync();
                break;
            case Native.WM_POWERBROADCAST when wp.ToInt32() == Native.PBT_POWERSETTINGCHANGE && Native.BrightnessOf(lp) is { } percent:
                OnBrightness(percent);
                break;
            case Native.WM_HOTKEY when wp.ToInt32() is HotkeyMute or HotkeyDown or HotkeyUp:
                ChangeVolume(wp.ToInt32() switch { HotkeyUp => 1, HotkeyDown => -1, _ => 0 });
                handled = true;
                break;
            case Native.WM_HOTKEY when wp.ToInt32() == HotkeyClip:
                if (_open && _tab == 2) Close_();
                else { OpenPinned(2); _pasteMode = true; RefreshClips(); }
                handled = true;
                break;
        }
        return IntPtr.Zero;
    }

    // ---------- Zustand ----------

    void Poll()
    {
        if (++_ticks % 10 == 0)
        {
            var full = Native.IsFullscreenAppActive(_hwnd);
            if (full != _hidden)
            {
                _hidden = full;
                if (full) { Close_(); Hide(); } else { Show(); Layout_(); }
                UpdateVolumeKeys();
            }
            if (!_hidden) Native.KeepOnTop(_hwnd);
            if (_open) RefreshClock();
            if (_open && _tab == 0 && _ticks % 20 == 0) RefreshWidgets();
        }
        SampleSystem();
        if (_ticks % 40 == 1) SampleAgents();
        if (_hidden || _ownDrag || _dialog) return;
        if (_open && _tab == 0 && Media.HasMedia && !_seeking) RefreshProgress();

        Native.GetCursorPos(out var raw);
        var p = PointFromScreen(new Point(raw.X, raw.Y));
        var now = Environment.TickCount64;
        double cx = Width / 2, half = _w.Value / 2;
        var inside = p.Y >= -2 && p.Y <= _h.Value + 4 && Math.Abs(p.X - cx) <= half + 6;
        var down = Native.LeftButtonDown;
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
            if (!inside || !down) DropFrame.Stroke = (Brush)new BrushConverter().ConvertFromString("#4A4A4E")!;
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
        var near = down && !_pressInside && p.Y < 60 && Math.Abs(p.X - cx) < 240 && !Native.IsMovingWindow();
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
        double w = 120, h = 8;
        var live = false;

        LiveCover.Visibility = LiveIcon.Visibility = LiveText.Visibility = LiveTime.Visibility = LiveWave.Visibility = LiveBar.Visibility = Visibility.Collapsed;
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
            else { LiveCover.Visibility = Visibility.Visible; LiveWave.Visibility = Visibility.Visible; }
        }
        else if (music || timer)
        {
            (w, h, live) = (music ? 184 : 124, LiveHeight, true);
            if (music) LiveCover.Visibility = Visibility.Visible;
            else ShowIcon(Timer.Running ? "\uE916" : "\uE769");
            if (timer) { LiveTime.Text = Timer.Text; LiveTime.Visibility = Visibility.Visible; }
            else LiveWave.Visibility = Visibility.Visible;
        }
        Live.Width = w; Live.Height = h;

        if (_open) (w, h) = (640, Full.Height = HeightOf(_tab));
        Fade(Live, live && !_open);
        Fade(Full, _open);
        if (LiveWave.IsVisible && LiveWave.Visibility == Visibility.Visible && !_open && !_hidden && Media.IsPlaying) _wave.Start(); else _wave.Stop();

        if (_w.Target == w && _h.Target == h) return;
        _w.Target = w; _h.Target = h;
        Animate();

        void ShowIcon(string g) { LiveIcon.Text = g; LiveIcon.Visibility = Visibility.Visible; }
        void ShowText(string s) { LiveText.Text = s; LiveText.Visibility = Visibility.Visible; }
    }

    double HeightOf(int tab) => tab == 2 && Clips.Items.Count < 4 ? 206 : PageHeight[tab];

    void Animate()
    {
        if (!SystemParameters.ClientAreaAnimation || !IsVisible) { _w.Snap(); _h.Snap(); DrawShape(); return; }
        if (_animating) return;
        _animating = true;
        _frame.Restart();
        CompositionTarget.Rendering += OnFrame;
    }

    void OnFrame(object? s, EventArgs e)
    {
        var dt = Math.Min(_frame.Elapsed.TotalSeconds, 0.04);
        if (dt < 0.002) return;
        _frame.Restart();
        var moving = _w.Step(dt) | _h.Step(dt);
        DrawShape();
        if (moving) return;
        CompositionTarget.Rendering -= OnFrame;
        _animating = false;
    }

    void DrawShape() => Clipped.Clip = Shape.Data = NotchShape.Build(Width / 2, _w.Value, Math.Max(2, _h.Value), 30);

    static void Fade(FrameworkElement el, bool show)
    {
        if (show) el.Visibility = Visibility.Visible;
        if (Equals(el.Tag, show)) return;
        el.Tag = show;
        var a = new DoubleAnimation(show ? 1 : 0, TimeSpan.FromMilliseconds(show ? 200 : 90)) { BeginTime = TimeSpan.FromMilliseconds(show ? 70 : 0) };
        if (!show) a.Completed += (_, _) => { if (Equals(el.Tag, false)) el.Visibility = Visibility.Collapsed; };
        el.BeginAnimation(OpacityProperty, a);
    }

    // ---------- Anzeige ----------

    public void Refresh() { RefreshClock(); RefreshMedia(); RefreshShelf(); RefreshClips(); RefreshFocus(); RefreshWidgets(); RefreshChat(); }

    void OnTab(object s, RoutedEventArgs e) => Select(s == Tab1 ? 1 : s == Tab2 ? 2 : s == Tab3 ? 3 : 0);

    internal void Select(int tab)
    {
        if (_tab == tab) return;
        _tab = tab;
        RadioButton[] tabs = [Tab0, Tab1, Tab2, Tab3];
        for (var i = 0; i < tabs.Length; i++) tabs[i].IsChecked = i == tab;
        FrameworkElement[] pages = [Page0, Page1, Page2, Page3, Page4, Page5, Page6];
        for (var i = 0; i < pages.Length; i++) pages[i].Visibility = i == tab ? Visibility.Visible : Visibility.Collapsed;
        pages[tab].BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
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
        accent.Freeze();
        ProgressFill.Background = accent;
        LiveWave.Fill = accent;
        SongTitle.Text = m.HasMedia ? m.Title : T("Gerade läuft nichts");
        SongTitle.TextWrapping = TextWrapping.NoWrap;
        SongArtist.Text = m.HasMedia ? m.Artist : T("Starte Musik in Spotify oder im Browser.");
        SongArtist.TextWrapping = m.HasMedia ? TextWrapping.NoWrap : TextWrapping.Wrap;
        Controls.Visibility = m.HasMedia ? Visibility.Visible : Visibility.Hidden;
        PlayButton.Content = m.IsPlaying ? "\uF8AE" : "\uF5B0";
        Progress.Cursor = m.CanSeek ? System.Windows.Input.Cursors.Hand : null;
        Brush? cover = m.Cover != null ? new ImageBrush(m.Cover) { Stretch = Stretch.UniformToFill } : null;
        Cover.Background = cover ?? (Brush)FindResource("Raised");
        LiveCover.Background = cover ?? (Brush)FindResource("Hover");
        CoverEmpty.Visibility = cover == null ? Visibility.Visible : Visibility.Collapsed;
        RefreshProgress();
        Layout_();
    }

    void RefreshProgress()
    {
        var known = Media.Duration > TimeSpan.Zero;
        Progress.Visibility = known ? Visibility.Visible : Visibility.Hidden;
        TimeNow.Text = known ? Format(Media.Position) : "";
        TimeEnd.Text = known ? Format(Media.Duration) : "";
        ProgressFill.Width = known ? Progress.ActualWidth * Math.Clamp(Media.Position / Media.Duration, 0, 1) : 0;
    }

    static string Format(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    void RefreshShelf()
    {
        var n = Shelf.Items.Count;
        var sel = Shelf.Items.Count(i => i.Selected);
        ShelfEmpty.Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShelfScroll.Visibility = ShelfActions.Visibility = n == 0 ? Visibility.Collapsed : Visibility.Visible;
        ShelfInfo.Text = sel > 0 ? T("{0} von {1} ausgewählt", sel, n) : n == 1 ? T("1 Datei") : T("{0} Dateien", n);
        Tab1.Content = n == 0 ? T("Ablage") : T("Ablage  {0}", n);
    }

    void RefreshClips()
    {
        var any = Clips.Items.Count > 0;
        ClipEmpty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        ClipScroll.Visibility = ClipActions.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        ClipEmptyTitle.Text = _settings.RecordClipboard ? T("Noch nichts kopiert") : T("Aufzeichnung ist aus");
        ClipEmptyText.Text = _settings.RecordClipboard ? T("Was du kopierst, erscheint hier, bis du Notch beendest.") : T("Einschalten kannst du sie in den Einstellungen.");
        ClipHint.Text = _pasteMode ? T("Klick fügt direkt ein") : T("Klick kopiert  ·  Strg+Alt+V öffnet diese Liste");
        Layout_();
    }

    void RefreshFocus()
    {
        FocusTime.Text = Timer.Text;
        FocusToggle.Content = Timer.Running ? T("Pause") : Timer.Active ? T("Weiter") : T("Starten");
        FocusReset.Visibility = Timer.Active ? Visibility.Visible : Visibility.Collapsed;
        FocusFill.Width = 592 * Math.Clamp(1 - Timer.Left / Timer.Total, 0, 1);
        foreach (Button b in Presets.Children)
            b.Background = (Brush)FindResource((int)b.Tag == (int)Timer.Total.TotalMinutes ? "Hover" : "Raised");
        RefreshFocusTile();
        Layout_();
    }

    // ---------- Musik ----------

    void OnPlayPause(object s, RoutedEventArgs e) => Media.PlayPause();
    void OnNext(object s, RoutedEventArgs e) => Media.Next();
    void OnPrevious(object s, RoutedEventArgs e) => Media.Previous();

    void OnSeekDown(object s, MouseButtonEventArgs e)
    {
        if (!Media.CanSeek) return;
        _seeking = Progress.CaptureMouse();
        OnSeekMove(s, e);
    }

    double SeekRatio(MouseEventArgs e) => Math.Clamp(e.GetPosition(Progress).X / Progress.ActualWidth, 0, 1);

    void OnSeekMove(object s, MouseEventArgs e)
    {
        if (!_seeking) return;
        ProgressFill.Width = SeekRatio(e) * Progress.ActualWidth;
        TimeNow.Text = Format(Media.Duration * SeekRatio(e));
    }

    void OnSeekUp(object s, MouseButtonEventArgs e)
    {
        if (!_seeking) return;
        _seeking = false;
        Progress.ReleaseMouseCapture();
        Media.Seek(Media.Duration * SeekRatio(e));
    }

    // ---------- Ablage ----------

    void OnDrag(object s, DragEventArgs e)
    {
        var ok = !_ownDrag && e.Data.GetDataPresent(DataFormats.FileDrop);
        // Nur «Kopieren» anbieten: Bei «Verschieben» würde der Explorer das Original löschen.
        e.Effects = ok && e.AllowedEffects.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy
            : ok && e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
        if (!ok) return;
        if (!_open || _tab != 1) Open(1);
        DropFrame.Stroke = (Brush)FindResource("Amber");
    }

    void OnDrop(object s, DragEventArgs e)
    {
        OnDrag(s, e);
        if (e.Effects != DragDropEffects.None && e.Data.GetData(DataFormats.FileDrop) is string[] files) AddFiles(files);
    }

    internal void AddFiles(string[] files)
    {
        Shelf.Add(files);
        Dispatcher.InvokeAsync(ShelfScroll.ScrollToRightEnd, DispatcherPriority.Loaded);
    }

    static T Of<T>(object s) => (T)((FrameworkElement)s).DataContext;

    void OnTileDown(object s, MouseButtonEventArgs e)
    {
        _pressed = Of<ShelfItem>(s);
        _dragStart = e.GetPosition(this);
        if (e.ClickCount != 2) return;
        _pressed = null;
        var path = Of<ShelfItem>(s).FullPath;
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception x) { Log.Write("Datei öffnen", x); }
    }

    void OnTileMove(object s, MouseEventArgs e)
    {
        if (_pressed == null || e.LeftButton != MouseButtonState.Pressed) return;
        var d = e.GetPosition(this) - _dragStart;
        if (Math.Abs(d.X) < 5 && Math.Abs(d.Y) < 5) return;
        var item = _pressed;
        _pressed = null;
        var files = (item.Selected ? Shelf.Items.Where(i => i.Selected) : [item]).Where(i => i.Exists).Select(i => i.FullPath).ToArray();
        if (files.Length == 0) { Shelf.RemoveMissing(); return; }
        _ownDrag = true;
        try { DragDrop.DoDragDrop((DependencyObject)s, new DataObject(DataFormats.FileDrop, files), DragDropEffects.Copy); }
        finally { _ownDrag = false; }
    }

    void OnTileUp(object s, MouseButtonEventArgs e)
    {
        if (_pressed == null) return;
        _pressed.Selected = !_pressed.Selected;
        _pressed = null;
        RefreshShelf();
    }

    void OnTileRemove(object s, RoutedEventArgs e) => Shelf.Items.Remove(Of<ShelfItem>(s));
    void OnShelfClear(object s, RoutedEventArgs e) => Shelf.Items.Clear();
    void OnShelfWheel(object s, MouseWheelEventArgs e) { ShelfScroll.ScrollToHorizontalOffset(ShelfScroll.HorizontalOffset - e.Delta); e.Handled = true; }

    async void OnShelfCopy(object s, RoutedEventArgs e)
    {
        Shelf.RemoveMissing();
        var files = Shelf.Targets().Select(i => i.FullPath).ToArray();
        if (files.Length > 0) ShelfInfo.Text = await ClipboardHistory.CopyAsync(new ClipItem { Files = files }.ToData()) ? T("Kopiert") : T("Zwischenablage ist gerade belegt");
    }

    async void OnZip(object s, RoutedEventArgs e) => await ZipSelection();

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

    async void OnClipClick(object s, MouseButtonEventArgs e)
    {
        var paste = _pasteMode;
        if (!await ClipboardHistory.CopyAsync(Of<ClipItem>(s).ToData())) { ClipHint.Text = T("Zwischenablage ist gerade belegt"); return; }
        if (!paste) { ClipHint.Text = T("Kopiert"); return; }
        Close_();
        // Die Notch hatte nie den Fokus, also landet Strg+V in der App davor.
        await Task.Delay(60);
        Native.SendPaste();
    }

    void OnClipRemove(object s, RoutedEventArgs e) { Clips.Items.Remove(Of<ClipItem>(s)); e.Handled = true; }
    void OnClipClear(object s, RoutedEventArgs e) => Clips.Items.Clear();

    // ---------- Fokus ----------

    void OnFocusToggle(object s, RoutedEventArgs e) => Timer.Toggle();
    void OnFocusReset(object s, RoutedEventArgs e) => Timer.Reset();

    // ---------- Nur für den Selbsttest ----------

    internal void SettleForTest()
    {
        _w.Snap(); _h.Snap(); DrawShape();
        foreach (var el in new FrameworkElement[] { Live, Full, Page0, Page1, Page2, Page3, Page4, Page5, Page6 }) el.BeginAnimation(OpacityProperty, null);
        Live.Opacity = _open ? 0 : 1;
        Full.Opacity = _open ? 1 : 0;
    }
    internal void HintForTest(bool on) { _hint = on; Layout_(); }
    internal void ToastForTest(string t) => Toast("", t, 60);
    internal Waveform WaveForTest => LiveWave;
}
