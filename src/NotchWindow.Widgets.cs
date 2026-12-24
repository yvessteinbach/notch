using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Path = Avalonia.Controls.Shapes.Path;
using System.Diagnostics;

namespace Notch;

/// <summary>Das Raster auf der Startseite und die Auswahl zum Hinzufügen.</summary>
internal sealed partial class NotchWindow
{
    internal const int PagePicker = 4, PageChat = 5;
    const double TileSize = 64, TileStep = 72;

    readonly SystemLoad _load = new();
    readonly Dictionary<string, Action> _faces = [];
    Task<List<AppEntry>>? _apps;
    int _slot, _pickerRun;

    Board _board = null!;
    readonly Dictionary<string, Control> _tiles = [];
    /// <summary>Läuft gerade ein Vergrössern: Ausgangslage, damit weggerückte Widgets wieder zurückfinden.</summary>
    (string Id, Area From, Board Start, Point Press, Edges Edges, bool Moved)? _resize;

    IPointer? _resizing;

    [Flags] internal enum Edges { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }

    void InitWidgets()
    {
        _board = Board.Load(_settings.Widgets, _settings.WidgetSizes);
        // Das Raster hält die Maus fest, weil die Kacheln während des Vergrösserns neu entstehen.
        WidgetGrid.PointerMoved += (_, e) => OnResizeMove(e.GetPosition(WidgetGrid));
        WidgetGrid.PointerReleased += (_, _) => EndResize(true);
        WidgetGrid.PointerCaptureLost += (_, e) => { if (e.Source == WidgetGrid) EndResize(false); };
        BuildGrid();
    }

    IBrush Res(string key) => (IBrush)this.FindResource(key)!;

    void RefreshWidgets() { _load.Sample(); foreach (var update in _faces.Values) update(); }
    void RefreshFocusTile() { if (_faces.TryGetValue("focus", out var update)) update(); }

    void BuildGrid(string? dropped = null, Vector offset = default)
    {
        // Wo die Kacheln gerade zu sehen sind: Von dort gleiten sie an den neuen Ort.
        var before = _tiles.ToDictionary(t => t.Key, t => new Rect(Canvas.GetLeft(t.Value), Canvas.GetTop(t.Value), t.Value.Width, t.Value.Height));
        if (dropped != null && before.TryGetValue(dropped, out var at)) before[dropped] = at.Translate(offset);
        WidgetGrid.Children.Clear();
        _faces.Clear();
        _tiles.Clear();
        _editTiles.Clear();
        foreach (var slot in _board.Free())
        {
            var empty = EmptyTile(slot);
            Canvas.SetLeft(empty, slot % Board.Columns * TileStep);
            Canvas.SetTop(empty, slot / Board.Columns * TileStep);
            WidgetGrid.Children.Add(empty);
        }
        foreach (var (id, area) in _board.Items)
        {
            var tile = _tiles[id] = WidgetTile(id, area);
            var to = RectOf(area);
            Canvas.SetLeft(tile, to.X); Canvas.SetTop(tile, to.Y);
            WidgetGrid.Children.Add(tile);
            if (id == dropped || id == _resize?.Id) tile.ZIndex = 1;
            if (!IsVisible || !before.TryGetValue(id, out var from) || from == to) continue;
            Anim.Run(this, tile, "glide", 0, 1, 180, x =>
            {
                Canvas.SetLeft(tile, from.X + (to.X - from.X) * x); Canvas.SetTop(tile, from.Y + (to.Y - from.Y) * x);
                tile.Width = from.Width + (to.Width - from.Width) * x; tile.Height = from.Height + (to.Height - from.Height) * x;
            });
        }
        RefreshWidgets();
    }

    static Rect RectOf(Area a) => new(a.X * TileStep, a.Y * TileStep, a.W * TileStep - 8, a.H * TileStep - 8);

    void SaveBoard()
    {
        _settings.Widgets = _board.Ids();
        _settings.WidgetSizes = _board.Sizes();
        _settings.Save();
    }

    internal void SetWidget(int slot, string id)
    {
        _board = _board.Set(slot, id);
        SaveBoard();
        BuildGrid();
    }

    /// <summary>Verschiebt oder vergrössert ein Widget. Falsch, wenn die anderen dann keinen Platz mehr hätten.</summary>
    internal bool PlaceWidget(string id, Area to)
    {
        if (_board.Place(id, to) is not { } next) return false;
        _board = next;
        SaveBoard();
        BuildGrid();
        return true;
    }

    // ---------- Bearbeiten ----------

    bool _editing;
    readonly List<Action> _editTiles = [];

    /// <summary>Kreuz und Griff gibt es nur hier. Beginnt mit langem Druck oder Rechtsklick auf ein Widget.</summary>
    internal void EditMode(bool on)
    {
        if (_editing == on) return;
        _editing = on;
        foreach (var update in _editTiles) update();
        ShowEdit();
    }

    void ShowEdit()
    {
        var on = _editing && _tab == 0;
        EditDone.IsVisible = on;
        Gear.IsVisible = !on;
        ShowOpenHud();
    }

    void OnEditDone(object? s, RoutedEventArgs e) => EditMode(false);

    // ---------- Vergrössern ----------

    /// <summary>Kanten, an denen Ziehen etwas bewirkt.</summary>
    Edges EdgesOf(string id, Area a)
    {
        var e = Edges.None;
        if (a.W > 1) e |= Edges.Left | Edges.Right;
        if (a.H > 1) e |= Edges.Top | Edges.Bottom;
        if (_board.Place(id, a with { X = a.X - 1, W = a.W + 1 }) != null) e |= Edges.Left;
        if (_board.Place(id, a with { W = a.W + 1 }) != null) e |= Edges.Right;
        if (_board.Place(id, a with { Y = a.Y - 1, H = a.H + 1 }) != null) e |= Edges.Top;
        if (_board.Place(id, a with { H = a.H + 1 }) != null) e |= Edges.Bottom;
        return e;
    }

    /// <summary>Ecke für den Griff: dort, wo das Widget wachsen kann, sonst unten rechts.</summary>
    static Edges CornerOf(Area a, Edges allowed)
    {
        var side = a.X + a.W < Board.Columns || a.X == 0 ? Edges.Right : Edges.Left;
        var end = a.Y + a.H < Board.Rows || a.Y == 0 ? Edges.Bottom : Edges.Top;
        return allowed == Edges.None ? Edges.None : side | end;
    }

    static Edges EdgeAt(Point p, double width, double height, Edges allowed, Edges corner)
    {
        const double zone = 9, grip = 22;
        // Am Griff ist die Fläche grösser, damit man ihn leicht erwischt.
        if (corner != Edges.None && (corner.HasFlag(Edges.Left) ? p.X : width - p.X) < grip && (corner.HasFlag(Edges.Top) ? p.Y : height - p.Y) < grip) return corner & allowed;
        var e = Edges.None;
        if (p.X < zone) e |= Edges.Left; else if (p.X > width - zone) e |= Edges.Right;
        if (p.Y < zone) e |= Edges.Top; else if (p.Y > height - zone) e |= Edges.Bottom;
        return e & allowed;
    }

    static readonly Cursor SizeX = new(StandardCursorType.SizeWestEast), SizeY = new(StandardCursorType.SizeNorthSouth),
        SizeDown = new(StandardCursorType.TopLeftCorner), SizeUp = new(StandardCursorType.TopRightCorner);
    static Cursor? CursorOf(Edges e) => e switch
    {
        Edges.None => null,
        Edges.Left or Edges.Right => SizeX,
        Edges.Top or Edges.Bottom => SizeY,
        Edges.Left | Edges.Top or Edges.Right | Edges.Bottom => SizeDown,
        _ => SizeUp
    };

    /// <summary>Fläche, wenn die Kanten um <paramref name="d"/> gezogen werden, eingerastet auf ganze Kacheln.</summary>
    internal static Area Pull(Area a, bool left, bool right, bool top, bool bottom, Vector d)
    {
        int dx = (int)Math.Round(d.X / TileStep), dy = (int)Math.Round(d.Y / TileStep);
        int x1 = a.X, y1 = a.Y, x2 = a.X + a.W, y2 = a.Y + a.H;
        if (left) x1 = Math.Clamp(x1 + dx, 0, x2 - 1);
        if (right) x2 = Math.Clamp(x2 + dx, x1 + 1, Board.Columns);
        if (top) y1 = Math.Clamp(y1 + dy, 0, y2 - 1);
        if (bottom) y2 = Math.Clamp(y2 + dy, y1 + 1, Board.Rows);
        return new(x1, y1, x2 - x1, y2 - y1);
    }

    internal void StartResize(string id, Area from, Edges edges, Point press, IPointer? pointer = null)
    {
        pointer?.Capture(WidgetGrid); // im Selbsttest gibt es keine Maus
        _resizing = pointer;
        _resize = (id, from, _board, press, edges, false);
        WidgetGrid.Cursor = CursorOf(edges);
    }

    internal void OnResizeMove(Point p)
    {
        if (_resize is not { } r) return;
        Vector d = p - r.Press;
        if (!r.Moved) { if (d.Length < 6) return; _resize = r with { Moved = true }; }
        var to = Pull(r.From, r.Edges.HasFlag(Edges.Left), r.Edges.HasFlag(Edges.Right), r.Edges.HasFlag(Edges.Top), r.Edges.HasFlag(Edges.Bottom), d);
        // Immer von der Ausgangslage aus rechnen, sonst wandern die anderen beim Hin und Her.
        if (to == _board.Find(r.Id) || (to == r.From ? r.Start : r.Start.Place(r.Id, to)) is not { } next) return;
        _board = next;
        BuildGrid();
    }

    internal void EndResize(bool keep)
    {
        if (_resize is not { } r) return;
        _resize = null;
        WidgetGrid.Cursor = null;
        _resizing?.Capture(null);
        _resizing = null;
        if (!r.Moved) return;
        if (keep) SaveBoard(); else _board = r.Start;
        BuildGrid();
    }

    // ---------- Kacheln ----------

    Control EmptyTile(int slot)
    {
        var frame = new Rectangle { RadiusX = 16, RadiusY = 16, Stroke = Res("Hover"), StrokeThickness = 1.5, StrokeDashArray = [4, 4] };
        var plus = Glyph("\uE710", 14, "Faint");
        var tile = new Grid { Width = TileSize, Height = TileSize, Background = Brushes.Transparent, Cursor = Hand, Children = { frame, plus } };
        ToolTip.SetTip(tile, T("Widget hinzufügen"));
        tile.PointerEntered += (_, _) => { frame.Stroke = Res("Faint"); plus.Foreground = Res("Ink"); };
        tile.PointerExited += (_, _) => { frame.Stroke = Res("Hover"); plus.Foreground = Res("Faint"); };
        tile.PointerReleased += (_, e) => { if (e.InitialPressMouseButton != MouseButton.Left || !Over(tile, e)) return; _slot = slot; Select(PagePicker); };
        return tile;
    }

    Control WidgetTile(string id, Area area)
    {
        var action = ActionOf(id);
        var active = _resize?.Id == id;
        var size = RectOf(area).Size;
        var back = new Border { CornerRadius = new(16), Background = Res(active ? "Hover" : "Raised") };
        var remove = new Button
        {
            Theme = ThemeOf("IconButton"), Content = "\uE711", FontSize = 8, Width = 20, Height = 20, Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3E)),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new(-4, -4, 0, 0)
        };
        ToolTip.SetTip(remove, T("Widget entfernen"));
        remove.Click += (_, _) => SetWidget(area.Slot, "");
        var edges = EdgesOf(id, area);
        var corner = CornerOf(area, edges);
        var grip = Grip(corner);
        // Das Kreuz sitzt links oben, ausser der Griff braucht diese Ecke.
        if (corner == (Edges.Left | Edges.Top)) { remove.HorizontalAlignment = HorizontalAlignment.Right; remove.Margin = new(0, -4, -4, 0); }
        var move = new TranslateTransform();
        var scale = new ScaleTransform(1, 1);
        var tilt = new RotateTransform();
        var hand = action != null ? Hand : null;
        var tile = new Grid
        {
            Width = size.Width, Height = size.Height, Background = Brushes.Transparent, Cursor = hand,
            RenderTransformOrigin = RelativePoint.Center, RenderTransform = new TransformGroup { Children = { scale, tilt, move } }, Children = { back, Face(id, _faces, area.W, area.H), grip, remove }
        };
        ToolTip.SetTip(tile, Notch.Widgets.NameOf(id));

        Point start = default;
        bool down = false, dragging = false, held = false;
        var hold = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        hold.Tick += (_, _) => { hold.Stop(); if (!down || dragging) return; held = true; Scale(1); EditMode(true); };
        if (id == "volume") tile.PointerWheelChanged += (_, e) => { ChangeVolume(Math.Sign(e.Delta.Y)); e.Handled = true; };
        _editTiles.Add(ShowTools);
        ShowTools();
        tile.PointerEntered += (_, _) => { if (_resize == null) Hover(true); };
        tile.PointerExited += (_, _) => { if (!active || _resize == null) Hover(false); };
        tile.PointerPressed += (_, e) =>
        {
            if (!e.Properties.IsLeftButtonPressed) return;
            var edge = !_editing ? Edges.None : EdgeAt(e.GetPosition(tile), tile.Bounds.Width, tile.Bounds.Height, edges, corner);
            if (edge != Edges.None) { StartResize(id, area, edge, e.GetPosition(WidgetGrid), e.Pointer); return; }
            start = e.GetPosition(WidgetGrid); down = true; e.Pointer.Capture(tile); held = false; Scale(0.94);
            if (!_editing) hold.Start();
        };
        tile.PointerMoved += (_, e) =>
        {
            if (!down) { tile.Cursor = _editing ? CursorOf(EdgeAt(e.GetPosition(tile), tile.Bounds.Width, tile.Bounds.Height, edges, corner)) : hand; return; }
            Vector d = e.GetPosition(WidgetGrid) - start;
            if (!dragging && d.Length < 6) return;
            if (!dragging) { dragging = true; Scale(1.06); hold.Stop(); tile.ZIndex = 1; }
            move.X = d.X; move.Y = d.Y;
        };
        tile.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Right && !down) { EditMode(!_editing); return; }
            if (!down) return;
            var (wasDrag, at) = (dragging, e.GetPosition(WidgetGrid));
            Reset();
            e.Pointer.Capture(null);
            if (!wasDrag) { if (!held && !_editing) action?.Invoke(); return; }
            if (SlotAt(at) < 0) return;
            var d = at - start;
            var to = area with
            {
                X = Math.Clamp(area.X + (int)Math.Round(d.X / TileStep), 0, Board.Columns - area.W),
                Y = Math.Clamp(area.Y + (int)Math.Round(d.Y / TileStep), 0, Board.Rows - area.H)
            };
            if (to == area || _board.Place(id, to) is not { } next) return;
            _board = next;
            SaveBoard();
            BuildGrid(id, d);
        };
        // Greift auch, wenn das System das Ziehen abbricht.
        tile.PointerCaptureLost += (_, _) => { if (down) Reset(); };
        return tile;

        void Reset() { hold.Stop(); down = dragging = false; move.X = move.Y = 0; Scale(1); tile.ZIndex = 0; }
        void Hover(bool on) => back.Background = Res(on ? "Hover" : "Raised");

        void ShowTools()
        {
            remove.IsVisible = _editing;
            grip.IsVisible = _editing && corner != Edges.None;
            tile.Cursor = _editing ? null : hand;
            // Leichtes Wackeln zeigt, dass man gerade bearbeitet. Grosse Kacheln weniger, sonst schwingen ihre Ränder zu weit.
            Anim.Stop(tile, "wobble");
            tilt.Angle = 0;
            if (_editing && !active) Anim.Swing(this, tile, "wobble", 1.0 / Math.Max(area.W, area.H), 140 + area.Slot * 7, v => tilt.Angle = v);
        }

        void Scale(double to)
        {
            Anim.Run(this, tile, "scale", scale.ScaleX, to, 110, v => scale.ScaleX = scale.ScaleY = v);
        }

        // Ein Bogen genau auf der runden Ecke, wie bei den Widgets von Apple.
        Canvas Grip(Edges at)
        {
            const double r = 16, from = 8 * Math.PI / 180, to = 82 * Math.PI / 180;
            bool left = at.HasFlag(Edges.Left), top = at.HasFlag(Edges.Top);
            Point On(double a) => new(left ? r - r * Math.Cos(a) : r * Math.Cos(a), top ? r - r * Math.Sin(a) : r * Math.Sin(a));
            var arc = new StreamGeometry();
            using (var g = arc.Open()) { g.BeginFigure(On(from), false); g.ArcTo(On(to), new(r, r), 0, false, left == top ? SweepDirection.Clockwise : SweepDirection.CounterClockwise); g.EndFigure(false); }
            return new Canvas
            {
                Width = r, Height = r, IsHitTestVisible = false,
                HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom,
                Children = { new Path { Data = arc, Stroke = Res("Ink"), StrokeThickness = 4, StrokeLineCap = PenLineCap.Round } }
            };
        }
    }

    internal static int SlotAt(Point p)
    {
        int x = (int)Math.Floor((p.X + 4) / TileStep), y = (int)Math.Floor((p.Y + 4) / TileStep);
        return x is >= 0 and < 3 && y is >= 0 and < 2 ? y * 3 + x : -1;
    }

    Action? ActionOf(string id) => id switch
    {
        "claude" or "chatgpt" => () => OpenChat(id),
        "volume" => () => ChangeVolume(0),
        "focus" => Timer.Toggle,
        "battery" when System_.PowerSettings is { } settings => () => Shell(settings),
        "system" when System_.TaskManager is { } tasks => () => Shell(tasks),
        _ when Notch.Widgets.AppOf(id) is { } app => () => { Close_(); app.Launch(); },
        _ => null
    };

    void Shell(string what) { Close_(); System_.Open(what); }

    static readonly IBrush Green = Solid(0x32, 0xD1, 0x5B), Red = Solid(0xFF, 0x5A, 0x4F), Clay = Solid(0xD9, 0x77, 0x57);
    static IBrush Solid(byte r, byte g, byte b) => new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromRgb(r, g, b));
    static readonly FontFeatureCollection Tabular = FontFeatureCollection.Parse("tnum");

    TextBlock Text(double size, FontWeight weight, string brush)
    {
        return new TextBlock { FontSize = size, FontWeight = weight, Foreground = Res(brush), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontFeatures = Tabular };
    }

    Icon Glyph(string g, double size, string brush) => new() { Code = g, FontSize = size, Foreground = Res(brush), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    Path Logo(string id, double size)
    {
        var p = new Path { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        DrawLogo(p, size, id);
        return p;
    }

    static readonly Geometry Knot = Geometry.Parse("F1 M22.2819 9.8211a5.9847 5.9847 0 0 0-.5157-4.9108 6.0462 6.0462 0 0 0-6.5098-2.9A6.0651 6.0651 0 0 0 4.9807 4.1818a5.9847 5.9847 0 0 0-3.9977 2.9 6.0462 6.0462 0 0 0 .7427 7.0966 5.98 5.98 0 0 0 .511 4.9107 6.051 6.051 0 0 0 6.5146 2.9001A5.9847 5.9847 0 0 0 13.2599 24a6.0557 6.0557 0 0 0 5.7718-4.2058 5.9894 5.9894 0 0 0 3.9977-2.9001 6.0557 6.0557 0 0 0-.7475-7.0729zm-9.022 12.6081a4.4755 4.4755 0 0 1-2.8764-1.0408l.1419-.0804 4.7783-2.7582a.7948.7948 0 0 0 .3927-.6813v-6.7369l2.02 1.1686a.071.071 0 0 1 .038.052v5.5826a4.504 4.504 0 0 1-4.4945 4.4944zm-9.6607-4.1254a4.4708 4.4708 0 0 1-.5346-3.0137l.142.0852 4.783 2.7582a.7712.7712 0 0 0 .7806 0l5.8428-3.3685v2.3324a.0804.0804 0 0 1-.0332.0615L9.74 19.9502a4.4992 4.4992 0 0 1-6.1408-1.6464zM2.3408 7.8956a4.485 4.485 0 0 1 2.3655-1.9728V11.6a.7664.7664 0 0 0 .3879.6765l5.8144 3.3543-2.0201 1.1685a.0757.0757 0 0 1-.071 0l-4.8303-2.7865A4.504 4.504 0 0 1 2.3408 7.872zm16.5963 3.8558L13.1038 8.364 15.1192 7.2a.0757.0757 0 0 1 .071 0l4.8303 2.7913a4.4944 4.4944 0 0 1-.6765 8.1042v-5.6772a.79.79 0 0 0-.407-.667zm2.0107-3.0231l-.142-.0852-4.7735-2.7818a.7759.7759 0 0 0-.7854 0L9.409 9.2297V6.8974a.0662.0662 0 0 1 .0284-.0615l4.8303-2.7866a4.4992 4.4992 0 0 1 6.6802 4.66zM8.3065 12.863l-2.02-1.1638a.0804.0804 0 0 1-.038-.0567V6.0742a4.4992 4.4992 0 0 1 7.3757-3.4537l-.142.0805L8.704 5.459a.7948.7948 0 0 0-.3927.6813zm1.0976-2.3654l2.602-1.4998 2.6069 1.4998v2.9994l-2.5974 1.4997-2.6067-1.4997Z");

    void DrawLogo(Path p, double size, string id)
    {
        if (id == "claude") { p.Fill = null; p.Stretch = Stretch.None; DrawStar(p, size); return; }
        p.Data = Knot; p.Stroke = null; p.Fill = Res("Ink"); p.Stretch = Stretch.Uniform;
    }

    static void DrawStar(Path p, double size)
    {
        var g = new GeometryGroup();
        double c = size / 2, w = size * 0.105;
        for (var i = 0; i < 10; i++)
        {
            double a = i * Math.PI / 5 + 0.16, r = c - w / 2 - (i % 2) * size * 0.05;
            g.Children.Add(new LineGeometry(new(c, c), new(c + r * Math.Cos(a), c + r * Math.Sin(a))));
        }
        p.Data = g; p.Stroke = Clay; p.StrokeThickness = w;
        p.StrokeLineCap = PenLineCap.Round;
    }

    // ---------- Auswahl ----------

    void OnSearch(object? s, TextChangedEventArgs e)
    {
        SearchHint.IsVisible = string.IsNullOrEmpty(Search.Text);
        _ = FillPicker();
    }

    void OnSearchKey(object? s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { Select(0); e.Handled = true; }
        else if (e.Key == Key.Enter && PickerWidgets.Children.Concat(PickerList.Children).FirstOrDefault() is { } first) { Pick((string)first.Tag!); e.Handled = true; }
    }

    internal async Task FillPicker()
    {
        var run = ++_pickerRun;
        var query = (Search.Text ?? "").Trim();
        PickerScroll.ScrollToHome();
        // Die eigenen Widgets sind sofort da, die Apps kommen nach.
        var widgets = FillGroup(PickerWidgetsHead, PickerWidgets, Notch.Widgets.BuiltIn.Select(b => b.Id), query);
        // Nur eine Abfrage aufs Mal: Zwei gleichzeitig kommen sich in der Shell in die Quere.
        _apps ??= AppEntry.AllAsync();
        if (!_apps.IsCompleted)
        {
            FillGroup(PickerAppsHead, PickerList, [], query);
            PickerInfo.Text = T("Apps werden geladen …");
            PickerInfo.IsVisible = true;
        }
        var apps = await _apps;
        if (run != _pickerRun) return;
        var found = widgets + FillGroup(PickerAppsHead, PickerList, apps.Select(Notch.Widgets.AppId), query);
        PickerInfo.Text = T("Nichts gefunden");
        PickerInfo.IsVisible = found == 0;
    }

    /// <summary>Füllt eine Gruppe der Auswahl. Ohne Treffer verschwindet auch ihr Titel.</summary>
    int FillGroup(TextBlock head, WrapPanel panel, IEnumerable<string> all, string query)
    {
        panel.Children.Clear();
        var faces = new Dictionary<string, Action>();
        foreach (var id in all.Where(id => !_settings.Widgets.Contains(id) && Notch.Widgets.NameOf(id).Contains(query, StringComparison.CurrentCultureIgnoreCase)))
            panel.Children.Add(PickerTile(id, faces));
        foreach (var update in faces.Values) update();
        head.IsVisible = panel.IsVisible = panel.Children.Count > 0;
        return panel.Children.Count;
    }

    Control PickerTile(string id, Dictionary<string, Action> faces)
    {
        var name = Notch.Widgets.NameOf(id);
        var back = new Border { CornerRadius = new(16), Background = Res("Raised") };
        var label = Text(11, FontWeight.Normal, "Muted");
        label.Text = name; label.HorizontalAlignment = HorizontalAlignment.Center; label.TextTrimming = TextTrimming.CharacterEllipsis; label.Margin = new(0, 6, 0, 0);
        var tile = new StackPanel
        {
            Tag = id, Width = 76, Margin = new(0, 0, 8, 12), Background = Brushes.Transparent, Cursor = Hand,
            Children = { new Grid { Width = TileSize, Height = TileSize, Children = { back, Face(id, faces, 1, 1) } }, label }
        };
        ToolTip.SetTip(tile, name);
        tile.PointerEntered += (_, _) => { back.Background = Res("Hover"); label.Foreground = Res("Ink"); };
        tile.PointerExited += (_, _) => { back.Background = Res("Raised"); label.Foreground = Res("Muted"); };
        tile.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == MouseButton.Left && Over(tile, e)) Pick(id); };
        return tile;
    }

    internal void Pick(string id) { SetWidget(_slot, id); Select(0); }
}
