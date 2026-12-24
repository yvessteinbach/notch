using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Button = System.Windows.Controls.Button;
using Forms = System.Windows.Forms;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Image = System.Windows.Controls.Image;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Path = System.Windows.Shapes.Path;
using Point = System.Windows.Point;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace Notch;

/// <summary>Das Raster auf der Startseite und die Auswahl zum Hinzufügen.</summary>
public partial class NotchWindow
{
    const int PagePicker = 4, PageChat = 5;
    const double TileSize = 64, TileStep = 72;

    readonly SystemLoad _load = new();
    readonly Dictionary<string, Action> _faces = [];
    Task<List<AppEntry>>? _apps;
    int _slot, _pickerRun;

    Board _board = null!;
    readonly Dictionary<string, FrameworkElement> _tiles = [];
    /// <summary>Läuft gerade ein Vergrössern: Ausgangslage, damit weggerückte Widgets wieder zurückfinden.</summary>
    (string Id, Area From, Board Start, Point Press, Edges Edges, bool Moved)? _resize;

    [Flags] internal enum Edges { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }

    void InitWidgets()
    {
        _board = Board.Load(_settings.Widgets, _settings.WidgetSizes);
        // Das Raster hält die Maus fest, weil die Kacheln während des Vergrösserns neu entstehen.
        WidgetGrid.MouseMove += (_, e) => OnResizeMove(e.GetPosition(WidgetGrid));
        WidgetGrid.MouseLeftButtonUp += (_, _) => EndResize(true);
        WidgetGrid.LostMouseCapture += (_, e) => { if (e.OriginalSource == WidgetGrid) EndResize(false); };
        BuildGrid();
    }

    Brush Res(string key) => (Brush)FindResource(key);

    void RefreshWidgets() { _load.Sample(); foreach (var update in _faces.Values) update(); }
    void RefreshFocusTile() { if (_faces.TryGetValue("focus", out var update)) update(); }

    void BuildGrid(string? dropped = null, Vector offset = default)
    {
        // Wo die Kacheln gerade zu sehen sind: Von dort gleiten sie an den neuen Ort.
        var before = _tiles.ToDictionary(t => t.Key, t => new Rect(Canvas.GetLeft(t.Value), Canvas.GetTop(t.Value), t.Value.Width, t.Value.Height));
        if (dropped != null && before.TryGetValue(dropped, out var at)) before[dropped] = Rect.Offset(at, offset);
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
            if (id == dropped || id == _resize?.Id) System.Windows.Controls.Panel.SetZIndex(tile, 1);
            if (!IsVisible || !SystemParameters.ClientAreaAnimation || !before.TryGetValue(id, out var from) || from == to) continue;
            Glide(tile, Canvas.LeftProperty, from.X, to.X); Glide(tile, Canvas.TopProperty, from.Y, to.Y);
            Glide(tile, WidthProperty, from.Width, to.Width); Glide(tile, HeightProperty, from.Height, to.Height);
        }
        RefreshWidgets();

        static void Glide(FrameworkElement el, DependencyProperty p, double from, double to)
        {
            if (from != to) el.BeginAnimation(p, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase(), FillBehavior = FillBehavior.Stop });
        }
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
        EditDone.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        Gear.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        ShowOpenHud();
    }

    void OnEditDone(object s, RoutedEventArgs e) => EditMode(false);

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

    static System.Windows.Input.Cursor? CursorOf(Edges e) => e switch
    {
        Edges.None => null,
        Edges.Left or Edges.Right => System.Windows.Input.Cursors.SizeWE,
        Edges.Top or Edges.Bottom => System.Windows.Input.Cursors.SizeNS,
        Edges.Left | Edges.Top or Edges.Right | Edges.Bottom => System.Windows.Input.Cursors.SizeNWSE,
        _ => System.Windows.Input.Cursors.SizeNESW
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

    internal void StartResize(string id, Area from, Edges edges, Point press)
    {
        if (IsVisible && !WidgetGrid.CaptureMouse()) return; // im Selbsttest gibt es kein Fenster
        _resize = (id, from, _board, press, edges, false);
        WidgetGrid.Cursor = CursorOf(edges);
    }

    internal void OnResizeMove(Point p)
    {
        if (_resize is not { } r) return;
        var d = p - r.Press;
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
        WidgetGrid.ReleaseMouseCapture();
        if (!r.Moved) return;
        if (keep) SaveBoard(); else _board = r.Start;
        BuildGrid();
    }

    // ---------- Kacheln ----------

    FrameworkElement EmptyTile(int slot)
    {
        var frame = new Rectangle { RadiusX = 16, RadiusY = 16, Stroke = Res("Hover"), StrokeThickness = 1.5, StrokeDashArray = [4, 4] };
        var plus = Glyph("\uE710", 14, "Faint");
        var tile = new Grid { Width = TileSize, Height = TileSize, Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = T("Widget hinzufügen"), Children = { frame, plus } };
        tile.MouseEnter += (_, _) => { frame.Stroke = Res("Faint"); plus.Foreground = Res("Ink"); };
        tile.MouseLeave += (_, _) => { frame.Stroke = Res("Hover"); plus.Foreground = Res("Faint"); };
        tile.MouseLeftButtonUp += (_, _) => { _slot = slot; Select(PagePicker); };
        return tile;
    }

    FrameworkElement WidgetTile(string id, Area area)
    {
        var action = ActionOf(id);
        var active = _resize?.Id == id;
        var size = RectOf(area).Size;
        var back = new Border { CornerRadius = new(16), Background = Res(active ? "Hover" : "Raised") };
        var remove = new Button
        {
            Style = (Style)FindResource("IconButton"), Content = "\uE711", FontSize = 8, Width = 20, Height = 20, Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3E)),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new(-4, -4, 0, 0), Visibility = Visibility.Hidden, ToolTip = T("Widget entfernen")
        };
        remove.Click += (_, _) => SetWidget(area.Slot, "");
        var edges = EdgesOf(id, area);
        var corner = CornerOf(area, edges);
        var grip = Grip(corner);
        // Das Kreuz sitzt links oben, ausser der Griff braucht diese Ecke.
        if (corner == (Edges.Left | Edges.Top)) { remove.HorizontalAlignment = HorizontalAlignment.Right; remove.Margin = new(0, -4, -4, 0); }
        var move = new TranslateTransform();
        var scale = new ScaleTransform(1, 1);
        var tilt = new RotateTransform();
        var hand = action != null ? System.Windows.Input.Cursors.Hand : null;
        var tile = new Grid
        {
            Width = size.Width, Height = size.Height, Background = Brushes.Transparent, ToolTip = Notch.Widgets.NameOf(id), Cursor = hand,
            RenderTransformOrigin = new(0.5, 0.5), RenderTransform = new TransformGroup { Children = { scale, tilt, move } }, Children = { back, Face(id, _faces, area.W, area.H), grip, remove }
        };

        Point start = default;
        bool down = false, dragging = false, held = false;
        var hold = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        hold.Tick += (_, _) => { hold.Stop(); if (!down || dragging) return; held = true; Scale(1); EditMode(true); };
        tile.MouseRightButtonUp += (_, _) => { if (!down) EditMode(!_editing); };
        if (id == "volume") tile.MouseWheel += (_, e) => { ChangeVolume(Math.Sign(e.Delta)); e.Handled = true; };
        _editTiles.Add(ShowTools);
        ShowTools();
        tile.MouseEnter += (_, _) => { if (_resize == null) Hover(true); };
        tile.MouseLeave += (_, _) => { if (!active || _resize == null) Hover(false); };
        tile.MouseLeftButtonDown += (_, e) =>
        {
            var edge = !_editing ? Edges.None : EdgeAt(e.GetPosition(tile), tile.ActualWidth, tile.ActualHeight, edges, corner);
            if (edge != Edges.None) { StartResize(id, area, edge, e.GetPosition(WidgetGrid)); return; }
            start = e.GetPosition(WidgetGrid); down = tile.CaptureMouse(); held = false; Scale(0.94);
            if (!_editing) hold.Start();
        };
        tile.MouseMove += (_, e) =>
        {
            if (!down) { tile.Cursor = _editing ? CursorOf(EdgeAt(e.GetPosition(tile), tile.ActualWidth, tile.ActualHeight, edges, corner)) : hand; return; }
            var d = e.GetPosition(WidgetGrid) - start;
            if (!dragging && d.Length < 6) return;
            if (!dragging) { dragging = true; Scale(1.06); hold.Stop(); System.Windows.Controls.Panel.SetZIndex(tile, 1); }
            move.X = d.X; move.Y = d.Y;
        };
        tile.MouseLeftButtonUp += (_, e) =>
        {
            if (!down) return;
            var (wasDrag, at) = (dragging, e.GetPosition(WidgetGrid));
            tile.ReleaseMouseCapture();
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
        // Greift auch, wenn Windows das Ziehen abbricht.
        tile.LostMouseCapture += (_, _) => { hold.Stop(); down = dragging = false; move.X = move.Y = 0; Scale(1); System.Windows.Controls.Panel.SetZIndex(tile, 0); };
        return tile;

        void Hover(bool on) => back.Background = Res(on ? "Hover" : "Raised");

        void ShowTools()
        {
            remove.Visibility = _editing ? Visibility.Visible : Visibility.Hidden;
            grip.Visibility = _editing && corner != Edges.None ? Visibility.Visible : Visibility.Hidden;
            tile.Cursor = _editing ? null : hand;
            // Leichtes Wackeln zeigt, dass man gerade bearbeitet. Grosse Kacheln weniger, sonst schwingen ihre Ränder zu weit.
            var wobble = _editing && !active && IsVisible && SystemParameters.ClientAreaAnimation;
            var angle = 1.0 / Math.Max(area.W, area.H);
            tilt.BeginAnimation(RotateTransform.AngleProperty, !wobble ? null : new DoubleAnimation(-angle, angle, TimeSpan.FromMilliseconds(140 + area.Slot * 7))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        }

        void Scale(double to)
        {
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(110)) { EasingFunction = new CubicEase() };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }

        // Ein Bogen genau auf der runden Ecke, wie bei den Widgets von Apple.
        Canvas Grip(Edges at)
        {
            const double r = 16, from = 8 * Math.PI / 180, to = 82 * Math.PI / 180;
            bool left = at.HasFlag(Edges.Left), top = at.HasFlag(Edges.Top);
            Point On(double a) => new(left ? r - r * Math.Cos(a) : r * Math.Cos(a), top ? r - r * Math.Sin(a) : r * Math.Sin(a));
            var arc = new PathGeometry([new PathFigure(On(from), [new ArcSegment(On(to), new(r, r), 0, false, left == top ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true)], false)]);
            return new Canvas
            {
                Width = r, Height = r, IsHitTestVisible = false,
                HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom,
                Children = { new Path { Data = arc, Stroke = Res("Ink"), StrokeThickness = 4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round } }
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
        "battery" => () => Shell("ms-settings:powersleep"),
        "system" => () => Shell("taskmgr.exe"),
        _ when Notch.Widgets.AppOf(id) is { } app => () => { Close_(); app.Launch(); },
        _ => null
    };

    void Shell(string what)
    {
        Close_();
        try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception e) { Log.Write(what, e); }
    }

    static readonly Brush Green = Solid(0x32, 0xD1, 0x5B), Red = Solid(0xFF, 0x5A, 0x4F), Clay = Solid(0xD9, 0x77, 0x57);
    static Brush Solid(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

    TextBlock Text(double size, FontWeight weight, string brush)
    {
        var t = new TextBlock { FontSize = size, FontWeight = weight, Foreground = Res(brush), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
        return t;
    }

    TextBlock Glyph(string g, double size, string brush)
    {
        var t = Text(size, FontWeights.Normal, brush);
        t.Text = g;
        t.FontFamily = (System.Windows.Media.FontFamily)FindResource("Icons");
        return t;
    }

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
        g.Freeze();
        p.Data = g; p.Stroke = Clay; p.StrokeThickness = w;
        p.StrokeStartLineCap = p.StrokeEndLineCap = PenLineCap.Round;
    }

    // ---------- Auswahl ----------

    void OnSearch(object s, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        _ = FillPicker();
    }

    void OnSearchKey(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { Select(0); e.Handled = true; }
        else if (e.Key == Key.Enter && PickerWidgets.Children.Cast<FrameworkElement>().Concat(PickerList.Children.Cast<FrameworkElement>()).FirstOrDefault() is { } first) { Pick((string)first.Tag); e.Handled = true; }
    }

    internal async Task FillPicker()
    {
        var run = ++_pickerRun;
        var query = Search.Text.Trim();
        PickerScroll.ScrollToTop();
        // Die eigenen Widgets sind sofort da, die Apps kommen nach.
        var widgets = FillGroup(PickerWidgetsHead, PickerWidgets, Notch.Widgets.BuiltIn.Select(b => b.Id), query);
        // Nur eine Abfrage aufs Mal: Zwei gleichzeitig kommen sich in der Shell in die Quere.
        _apps ??= AppEntry.AllAsync();
        if (!_apps.IsCompleted)
        {
            FillGroup(PickerAppsHead, PickerList, [], query);
            PickerInfo.Text = T("Apps werden geladen …");
            PickerInfo.Visibility = Visibility.Visible;
        }
        var apps = await _apps;
        if (run != _pickerRun) return;
        var found = widgets + FillGroup(PickerAppsHead, PickerList, apps.Select(Notch.Widgets.AppId), query);
        PickerInfo.Text = T("Nichts gefunden");
        PickerInfo.Visibility = found == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Füllt eine Gruppe der Auswahl. Ohne Treffer verschwindet auch ihr Titel.</summary>
    int FillGroup(TextBlock head, WrapPanel panel, IEnumerable<string> all, string query)
    {
        panel.Children.Clear();
        var faces = new Dictionary<string, Action>();
        foreach (var id in all.Where(id => !_settings.Widgets.Contains(id) && Notch.Widgets.NameOf(id).Contains(query, StringComparison.CurrentCultureIgnoreCase)))
            panel.Children.Add(PickerTile(id, faces));
        foreach (var update in faces.Values) update();
        head.Visibility = panel.Visibility = panel.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        return panel.Children.Count;
    }

    FrameworkElement PickerTile(string id, Dictionary<string, Action> faces)
    {
        var name = Notch.Widgets.NameOf(id);
        var back = new Border { CornerRadius = new(16), Background = Res("Raised") };
        var label = Text(11, FontWeights.Normal, "Muted");
        label.Text = name; label.TextTrimming = TextTrimming.CharacterEllipsis; label.Margin = new(0, 6, 0, 0);
        var tile = new StackPanel
        {
            Tag = id, Width = 76, Margin = new(0, 0, 8, 12), Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = name,
            Children = { new Grid { Width = TileSize, Height = TileSize, Children = { back, Face(id, faces, 1, 1) } }, label }
        };
        tile.MouseEnter += (_, _) => { back.Background = Res("Hover"); label.Foreground = Res("Ink"); };
        tile.MouseLeave += (_, _) => { back.Background = Res("Raised"); label.Foreground = Res("Muted"); };
        tile.MouseLeftButtonUp += (_, _) => Pick(id);
        return tile;
    }

    internal void Pick(string id) { SetWidget(_slot, id); Select(0); }
}
