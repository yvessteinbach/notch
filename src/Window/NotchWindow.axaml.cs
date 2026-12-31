using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace Notch;

/// <summary>The pages of the open notch. The first four have a tab.</summary>
internal enum Page
{
    Home,
    Shelf,
    Clipboard,
    Focus,
    Picker,
    Chat,
    Settings,
}

/// <summary>The notch itself: opening, closing, size and input. Each feature has its own part of the class.</summary>
internal sealed partial class NotchWindow : Window
{
    internal const double LiveHeight = 34;
    static readonly double[] PageHeight = [220, 244, 336, 206, 336, 440, 432];

    readonly Settings _settings;
    static readonly Platform Os = Platform.Current;
    static readonly Cursor Hand = new(StandardCursorType.Hand);
    static readonly IBrush DropIdle = Solid(0x4A, 0x4A, 0x4E);
    internal readonly MediaService Media = Os.Media;
    internal readonly Shelf Shelf;
    internal readonly ClipboardHistory Clips;
    internal readonly FocusTimer Timer;
    internal readonly Updates Updates;
    readonly Spring _w = new(120),
        _h = new(8);
    readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromMilliseconds(50) };
    readonly DispatcherTimer _wave = new() { Interval = TimeSpan.FromMilliseconds(33) };
    TimeSpan _lastFrame;

    /// <summary>Camera cutout on a MacBook. The content starts below it.</summary>
    internal Size Cutout = Os.Cutout;
    PointerPressedEventArgs? _press;
    bool _open,
        _pinned,
        _hint,
        _ownDrag,
        _animating,
        _pressInside,
        _wasDown,
        _pasteMode,
        _hidden,
        _seeking,
        _shown;

    /// <summary>Null only until the first page is selected.</summary>
    Page? _page;
    int _ticks;
    long _insideSince,
        _outsideSince,
        _hintSince;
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
        Updates = new(() => _settings.CheckUpdates);
        Anim.Enabled &= Os.Animations;
        InitializeComponent();
        Os.Prepare(this);
        if (OperatingSystem.IsLinux())
            X11Properties.SetNetWmWindowType(this, Avalonia.Controls.Platform.X11NetWmWindowType.Dock);
        ApplyCutout();
        // Tunnelling, so we handle these before the text box or the list does.
        Search.AddHandler(KeyDownEvent, OnSearchKey, RoutingStrategies.Tunnel);
        ChatInput.AddHandler(KeyDownEvent, OnChatKey, RoutingStrategies.Tunnel);
        ShelfScroll.AddHandler(PointerWheelChangedEvent, OnShelfWheel, RoutingStrategies.Tunnel);

        ShelfList.ItemsSource = Shelf.Items;
        ClipList.ItemsSource = Clips.Items;
        Shelf.Items.CollectionChanged += (_, _) => RefreshShelf();
        Clips.Items.CollectionChanged += (_, _) => RefreshClips();
        Media.Changed += RefreshMedia;
        Media.TrackChanged += () =>
        {
            if (_settings.ShowLive && !_noticing)
                ShowToast("", $"{Media.Title}  ·  {Media.Artist}".TrimEnd(' ', '·'), 3);
        };
        Timer.Changed += RefreshFocus;
        // Skip InitTip while hover cards are disabled.
        InitChat();
        InitWidgets();
        InitHud();
        InitSettings();
        Timer.Finished += () =>
        {
            Os.Beep();
            if (!_open || _page != Page.Focus)
                Notify("focus", "\uE73E", T("Time's up. Take a break."), 8);
        };

        foreach (var m in new[] { 5, 15, 25, 50 })
        {
            var b = new Button
            {
                Content = $"{m} min",
                Tag = m,
                Theme = ThemeOf("TextButton"),
                Margin = new(0, 0, 8, 0),
            };
            b.Click += (_, _) =>
            {
                _settings.FocusMinutes = m;
                _settings.Save();
                Timer.Set(TimeSpan.FromMinutes(m));
            };
            Presets.Children.Add(b);
        }

        _toastEnd.Tick += (_, _) => EndToast();
        _poll.Tick += (_, _) => Poll();
        _wave.Tick += (_, _) => LiveWave.Push(Os.Peak());
        AddHandler(DragDrop.DragEnterEvent, OnDrag);
        AddHandler(DragDrop.DragOverEvent, OnDrag);
        AddHandler(DragDrop.DropEvent, OnDrop);

        Select(VisibleTab(Page.Home));
        Refresh();
        _w.Snap();
        _h.Snap();
        DrawShape();
    }

    // ---------- Window ----------

    ControlTheme ThemeOf(string key) => (ControlTheme)this.FindResource(key)!;

    void ApplyCutout()
    {
        Height = 800 + Cutout.Height;
        Full.Margin = new(0, Cutout.Height, 0, 0);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        // Is called again after hiding in full screen.
        if (_shown || SelfTest.Running)
            return;
        _shown = true;
        Os.Attach(this);
        Os.ClipboardChanged += () =>
        {
            if (Clipboard is { } c)
                _ = Clips.CaptureAsync(c);
        };
        Os.BrightnessChanged += OnBrightness;
        Os.HotkeyPressed += OnHotkey;
        Screens.Changed += OnDisplayChanged;
        Place();
        UpdateInputArea(false);
        UpdateVolumeKeys();
        _poll.Start();
        Updates.Start();
        _ = Media.StartAsync();
    }

    protected override void OnClosed(EventArgs e)
    {
        _poll.Stop();
        Updates.Stop();
        Lang.Changed -= Relabel;
        if (_shown)
            Os.Detach();
        foreach (var c in Chats)
            c.Dispose();
        base.OnClosed(e);
    }

    void OnDisplayChanged(object? s, EventArgs e) => Dispatcher.UIThread.Post(Place, DispatcherPriority.Background);

    void Place()
    {
        if (Os.Cutout != Cutout)
        {
            Cutout = Os.Cutout;
            ApplyCutout();
        }
        UpdateNotch();
        Os.Place(this);
        UpdateInputArea(false);
    }

    void OnHotkey(Hotkey key)
    {
        if (key != Hotkey.Clipboard)
        {
            ChangeVolume(
                key switch
                {
                    Hotkey.VolumeUp => 1,
                    Hotkey.VolumeDown => -1,
                    _ => 0,
                }
            );
            return;
        }
        if (_open && _page == Page.Clipboard)
            Collapse();
        else
        {
            OpenPinned(Page.Clipboard);
            _pasteMode = true;
            RefreshClips();
        }
    }

    // ---------- State ----------

    void Poll()
    {
        if (++_ticks % 10 == 0)
        {
            var full = Os.FullscreenApp;
            if (full != _hidden)
            {
                _hidden = full;
                if (full)
                {
                    Collapse();
                    Hide();
                }
                else
                {
                    Show();
                    Place();
                    UpdateNotch();
                }
                UpdateVolumeKeys();
            }
            NextNotice();
            if (!_hidden)
                Os.KeepOnTop();
            if (_open)
                RefreshClock();
            if (_open && _basePage == Page.Home && _ticks % 20 == 0)
                RefreshWidgets();
        }
        SampleSystem();
        if (_ticks % 40 == 1)
            SampleAgents();
        if (_hidden || _ownDrag || _dialog)
            return;
        if (_open && _basePage == Page.Home && Media.HasMedia && !_seeking)
            RefreshProgress();

        var (p, down) = Os.Pointer(this);
        var now = Environment.TickCount64;
        double cx = Width / 2,
            half = _w.Value / 2;
        var inside = p.Y >= -2 && p.Y <= InputHeight + 4 && Math.Abs(p.X - cx) <= half + 6;
        if (down && !_wasDown)
            _pressInside = inside;
        var pressed = down && !_wasDown;
        _wasDown = down;

        if (_open)
        {
            if (inside)
            {
                _pinned = false;
                _outsideSince = 0;
            }
            else if (_pinned || NeedsKeys || CardOpen)
            {
                if (pressed)
                    Collapse();
            }
            else if (down && _pressInside) { }
            else
            {
                if (_outsideSince == 0)
                    _outsideSince = now;
                if (now - _outsideSince > 380)
                    Collapse();
            }
            // The system does not always report that the pointer has left.
            if (!inside)
                ForgetTip();
            if (!inside || !down)
                DropFrame.Stroke = DropIdle;
            return;
        }

        // Dwell briefly, so passing by on the way to a tab does not open anything.
        if (inside && !down)
        {
            if (_insideSince == 0)
                _insideSince = now;
            if (now - _insideSince > 140)
                Open(VisibleTab(_basePage));
        }
        else
            _insideSince = 0;

        // Something is being dragged nearby: enlarge the target.
        var near = down && !_pressInside && p.Y < 60 && Math.Abs(p.X - cx) < 240 && !Os.MovingWindow;
        if (!near)
            _hintSince = 0;
        else if (_hintSince == 0)
            _hintSince = now;
        var hint = near && now - _hintSince > 150;
        if (hint != _hint)
        {
            _hint = hint;
            UpdateNotch();
        }
    }

    public void OpenPinned(Page page)
    {
        if (_hidden)
            return;
        Open(page == Page.Home ? VisibleTab(page) : page);
        _pinned = true;
    }

    internal void Open(Page page)
    {
        _open = true;
        _hint = false;
        _outsideSince = _insideSince = 0;
        _pasteMode = false;
        Shelf.RemoveMissing();
        if (page != _page)
            Select(page);
        ShowOpenHud();
        Refresh();
        UpdateTyping();
    }

    internal void Collapse()
    {
        if (!_open)
            return;
        _open = _pinned = _pasteMode = false;
        EditMode(false);
        ForgetTip();
        _insideSince = 0;
        UpdateTyping();
        UpdateNotch();
        NextNotice();
    }

    void ShowToast(string icon, string text, double seconds)
    {
        _toast = (icon, text);
        _toastEnd.Stop();
        _toastEnd.Interval = TimeSpan.FromSeconds(seconds);
        _toastEnd.Start();
        UpdateNotch();
    }

    void EndToast()
    {
        _toastEnd.Stop();
        _toast = null;
        _noticing = false;
        UpdateNotch();
        NextNotice();
    }

    /// <summary>Derives the size and content of the notch from the current state.</summary>
    void UpdateNotch()
    {
        var music = _settings.ShowLive && Media.HasMedia && Media.IsPlaying;
        var timer = _settings.ShowLive && Timer.Active;
        var (w, h) = Cutout == default ? (120.0, 8.0) : (Cutout.Width, Cutout.Height);
        var live = false;

        LiveCover.IsVisible = LiveIcon.IsVisible = LiveText.IsVisible = LiveTime.IsVisible = LiveWave.IsVisible = LiveBar.IsVisible = false;
        LiveIcon.Foreground = LiveTime.Foreground = Res("Brand");
        if (_hint)
        {
            (w, h, live) = (160, 44, true);
            ShowIcon("\uE896");
            ShowText(T("Drop here"));
            LiveText.Margin = new(42, 0, 14, 1);
        }
        else if (_hud is { } hud)
            (w, h, live) = (LayoutHud(hud), LiveHeight, true);
        else if (_toast is { } t)
        {
            ShowText(t.Text);
            LiveText.Margin = t.Icon == "" ? new(40, 0, 40, 1) : new(42, 0, 18, 1);
            LiveText.Measure(new(double.PositiveInfinity, LiveHeight));
            (w, h, live) = (Math.Clamp(Math.Ceiling(LiveText.DesiredSize.Width) + 2, 120, 460), LiveHeight, true);
            if (t.Icon != "")
                ShowIcon(t.Icon);
            else
            {
                LiveCover.IsVisible = true;
                LiveWave.IsVisible = true;
            }
        }
        else if (music || timer)
        {
            (w, h, live) = (music ? 184 : 124, LiveHeight, true);
            if (music)
                LiveCover.IsVisible = true;
            else
                ShowIcon(Timer.Running ? "\uE916" : "\uE769");
            if (timer)
            {
                LiveTime.Text = Timer.Text;
                LiveTime.IsVisible = true;
            }
            else
                LiveWave.IsVisible = true;
        }
        // Next to the camera there is only room for small things left and right, anything with text moves below.
        if (live && Cutout != default)
        {
            var beside = !_hint && _hud == null && _toast == null;
            Live.Margin = new(0, beside ? 0 : Cutout.Height, 0, 0);
            Live.Height = beside ? Cutout.Height : h;
            Live.Width = w = beside ? Cutout.Width + (timer ? 124 : 84) : Math.Max(w, Cutout.Width);
            h = beside ? Cutout.Height : h + Cutout.Height;
        }
        else
        {
            Live.Width = w;
            Live.Height = h;
        }

        if (_open)
            (w, h) = (640, (Full.Height = HeightOf(_basePage)) + Cutout.Height);
        UpdateCard();
        Fade(Live, live && !_open);
        Fade(Full, _open);
        if (LiveWave.IsVisible && !_open && !_hidden && Media.IsPlaying)
            _wave.Start();
        else
            _wave.Stop();

        if (_w.Target == w && _h.Target == h)
            return;
        _w.Target = w;
        _h.Target = h;
        Animate();

        void ShowIcon(string g)
        {
            LiveIcon.Code = g;
            LiveIcon.IsVisible = true;
        }
        void ShowText(string s)
        {
            LiveText.Text = s;
            LiveText.IsVisible = true;
        }
    }

    double HeightOf(Page page) => page == Page.Clipboard && Clips.Items.Count < 4 ? 206 : PageHeight[(int)page];

    void Animate()
    {
        if (!Anim.Enabled || !IsVisible)
        {
            _w.Snap();
            _h.Snap();
            DrawShape();
            UpdateInputArea(false);
            return;
        }
        UpdateInputArea(true);
        if (_animating)
            return;
        _animating = true;
        _lastFrame = Anim.Clock();
        RequestAnimationFrame(OnFrame);
    }

    void OnFrame(TimeSpan _)
    {
        var now = Anim.Clock();
        var dt = Math.Min((now - _lastFrame).TotalSeconds, 0.04);
        _lastFrame = now;
        var moving = _w.Step(dt) | _h.Step(dt);
        DrawShape();
        if (moving)
        {
            RequestAnimationFrame(OnFrame);
            return;
        }
        _animating = false;
        UpdateInputArea(false);
    }

    void DrawShape() => Clipped.Clip = Shape.Show(Width / 2, _w.Value, Math.Max(2, _h.Value));

    /// <summary>Clicks beside the notch go to the window below. While it moves, the larger of the two areas counts.</summary>
    void UpdateInputArea(bool moving)
    {
        if (!_shown)
            return;
        // Extra room for the curved corners and the overshoot of the spring.
        double w = (moving ? Math.Max(_w.Value, _w.Target) : _w.Target) + 48,
            h = (moving ? Math.Max(_h.Value, _h.Target) : _h.Target) + (moving ? 12 : 2);
        // The Windows input region also clips drawing, including the closing animation.
        if (FlyoutCard.IsVisible)
        {
            w = Math.Max(w, FlyoutCard.Width + 24);
            h = Math.Max(h, FlyoutCard.Margin.Top + FlyoutCard.Height + 12);
        }
        var area = new Rect((Width - w) / 2, 0, w, h);
        Os.SetInputArea(this, TipArea is { } tip ? area.Union(tip) : area);
    }

    void Fade(Control el, bool show)
    {
        if (show)
            el.IsVisible = true;
        if (Equals(el.Tag, show))
            return;
        el.Tag = show;
        Anim.Run(
            this,
            el,
            "fade",
            el.Opacity,
            show ? 1 : 0,
            show ? 200 : 90,
            v => el.Opacity = v,
            show ? 70 : 0,
            x => x,
            () =>
            {
                if (Equals(el.Tag, false))
                    el.IsVisible = false;
            }
        );
    }

    /// <summary>Invisible, but keeps its place.</summary>
    static void Conceal(Control el, bool hide)
    {
        el.Opacity = hide ? 0 : 1;
        el.IsHitTestVisible = !hide;
    }

    // ---------- Display ----------

    public void Refresh()
    {
        RefreshClock();
        RefreshMedia();
        RefreshShelf();
        RefreshClips();
        RefreshFocus();
        RefreshWidgets();
        RefreshChat();
    }

    void OnTab(object? s, RoutedEventArgs e)
    {
        if (!_updatingTabs && s is RadioButton { IsChecked: true })
            Select(
                s == ShelfTab ? Page.Shelf
                : s == ClipboardTab ? Page.Clipboard
                : s == FocusTab ? Page.Focus
                : Page.Home
            );
    }

    internal void Select(Page page)
    {
        if (_page == page)
            return;
        _page = page;
        ForgetTip();
        if (page is not (Page.Chat or Page.Settings))
            _basePage = page;
        else if (_basePage == Page.Picker || page == Page.Chat)
            _basePage = VisibleTab(Page.Home);
        ShowTabs();
        ShowPages();
        if (page == Page.Settings)
            BuildLayout();
        if (page != Page.Home && page != Page.Picker)
            EditMode(false);
        Gear.Foreground = Res(page == Page.Settings ? "Ink" : "Muted");
        ShowEdit();
        if (_open)
            UpdateTyping();
        UpdateNotch();
    }

    void ShowPages()
    {
        Control[] pages = [HomePage, ShelfPage, ClipboardPage, FocusPage, PickerPage, ChatPage, SettingsPage];
        for (var i = 0; i < pages.Length; i++)
        {
            var shown = pages[i];
            var visible = i == (int)_basePage || i == (int?)_page;
            if (visible && !shown.IsVisible)
                Anim.Run(this, shown, "fade", 0, 1, 160, v => shown.Opacity = v, ease: x => x);
            shown.IsVisible = visible;
        }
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
        var accent = Res("Brand");
        ProgressFill.Background = accent;
        LiveWave.Fill = accent;
        SongTitle.Text = m.HasMedia ? m.Title : T("Nothing playing");
        SongTitle.TextWrapping = TextWrapping.NoWrap;
        SongArtist.Text = m.HasMedia ? m.Artist : T("Start music in Spotify or your browser.");
        SongArtist.TextWrapping = m.HasMedia ? TextWrapping.NoWrap : TextWrapping.Wrap;
        Conceal(Controls, !m.HasMedia);
        PlayButton.Content = m.IsPlaying ? "\uF8AE" : "\uF5B0";
        Progress.Cursor = m.CanSeek ? Hand : null;
        IBrush? cover = m.Cover != null ? new ImageBrush(m.Cover) { Stretch = Stretch.UniformToFill } : null;
        Cover.Background = cover ?? Res("Raised");
        LiveCover.Background = cover ?? Res("Hover");
        CoverEmpty.IsVisible = cover == null;
        RefreshProgress();
        UpdateNotch();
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
        ShelfInfo.Text =
            sel > 0 ? T("{0} of {1} selected", sel, n)
            : n == 1 ? T("1 file")
            : T("{0} files", n);
        ShelfTab.Content = n == 0 ? T("Shelf") : T("Shelf  {0}", n);
    }

    void RefreshClips()
    {
        var any = Clips.Items.Count > 0;
        ClipEmpty.IsVisible = !any;
        ClipScroll.IsVisible = ClipActions.IsVisible = any;
        ClipEmptyTitle.Text = _settings.RecordClipboard ? T("Nothing copied yet") : T("Recording is off");
        ClipEmptyText.Text = _settings.RecordClipboard
            ? T("What you copy shows up here until you quit Notch.")
            : T("You can turn it on in the settings.");
        ClipHint.Text = _pasteMode ? T("Click to paste right away") : T("Click to copy  ·  {0} opens this list", Os.ClipboardKeys);
        UpdateNotch();
    }

    void RefreshFocus()
    {
        FocusTime.Text = Timer.Text;
        FocusToggle.Content =
            Timer.Running ? T("Pause")
            : Timer.Active ? T("Resume")
            : T("Start");
        FocusReset.IsVisible = Timer.Active;
        FocusFill.Width = 592 * Math.Clamp(1 - Timer.Left / Timer.Total, 0, 1);
        foreach (var b in Presets.Children.OfType<Button>())
            b.Background = Res((int)b.Tag! == (int)Timer.Total.TotalMinutes ? "Hover" : "Raised");
        RefreshFocusTile();
        UpdateNotch();
    }
}
