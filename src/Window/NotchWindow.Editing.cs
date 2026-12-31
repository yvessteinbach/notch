using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace Notch;

/// <summary>Edit mode: moving, resizing and removing widgets.</summary>
internal sealed partial class NotchWindow
{
    bool _editing;
    readonly List<Action> _editTiles = [];

    /// <summary>The remove button and the grip only appear here. Starts with a long press or a right-click on a widget.</summary>
    internal void EditMode(bool on)
    {
        if (_editing == on)
            return;
        _editing = on;
        ForgetTip();
        foreach (var update in _editTiles)
            update();
        ShowEdit();
    }

    void ShowEdit()
    {
        var on = _editing && _page == Page.Home;
        EditDone.IsVisible = on;
        Gear.IsVisible = !on;
        ShowOpenHud();
    }

    void OnEditDone(object? s, RoutedEventArgs e) => EditMode(false);

    // ---------- Resizing ----------

    /// <summary>Edges where dragging has an effect.</summary>
    Edges EdgesOf(string id, Area a)
    {
        var e = Edges.None;
        if (a.W > 1)
            e |= Edges.Left | Edges.Right;
        if (a.H > 1)
            e |= Edges.Top | Edges.Bottom;
        if (_board.Place(id, a with { X = a.X - 1, W = a.W + 1 }) != null)
            e |= Edges.Left;
        if (_board.Place(id, a with { W = a.W + 1 }) != null)
            e |= Edges.Right;
        if (_board.Place(id, a with { Y = a.Y - 1, H = a.H + 1 }) != null)
            e |= Edges.Top;
        if (_board.Place(id, a with { H = a.H + 1 }) != null)
            e |= Edges.Bottom;
        return e;
    }

    /// <summary>Corner for the grip: where the widget can grow, otherwise bottom right.</summary>
    static Edges CornerOf(Area a, Edges allowed)
    {
        var side = a.X + a.W < Board.Columns || a.X == 0 ? Edges.Right : Edges.Left;
        var end = a.Y + a.H < Board.Rows || a.Y == 0 ? Edges.Bottom : Edges.Top;
        return allowed == Edges.None ? Edges.None : side | end;
    }

    static Edges EdgeAt(Point p, double width, double height, Edges allowed, Edges corner)
    {
        const double zone = 9,
            grip = 22;
        // The area around the grip is larger so it is easy to hit.
        if (
            corner != Edges.None
            && (corner.HasFlag(Edges.Left) ? p.X : width - p.X) < grip
            && (corner.HasFlag(Edges.Top) ? p.Y : height - p.Y) < grip
        )
            return corner & allowed;
        var e = Edges.None;
        if (p.X < zone)
            e |= Edges.Left;
        else if (p.X > width - zone)
            e |= Edges.Right;
        if (p.Y < zone)
            e |= Edges.Top;
        else if (p.Y > height - zone)
            e |= Edges.Bottom;
        return e & allowed;
    }

    static readonly Cursor SizeX = new(StandardCursorType.SizeWestEast),
        SizeY = new(StandardCursorType.SizeNorthSouth),
        SizeDown = new(StandardCursorType.TopLeftCorner),
        SizeUp = new(StandardCursorType.TopRightCorner);

    static Cursor? CursorOf(Edges e) =>
        e switch
        {
            Edges.None => null,
            Edges.Left or Edges.Right => SizeX,
            Edges.Top or Edges.Bottom => SizeY,
            Edges.Left | Edges.Top or Edges.Right | Edges.Bottom => SizeDown,
            _ => SizeUp,
        };

    /// <summary>Area after dragging the edges by <paramref name="d"/>, snapped to whole tiles.</summary>
    internal static Area Pull(Area a, bool left, bool right, bool top, bool bottom, Vector d)
    {
        int dx = (int)Math.Round(d.X / TileStep),
            dy = (int)Math.Round(d.Y / TileStep);
        int x1 = a.X,
            y1 = a.Y,
            x2 = a.X + a.W,
            y2 = a.Y + a.H;
        if (left)
            x1 = Math.Clamp(x1 + dx, 0, x2 - 1);
        if (right)
            x2 = Math.Clamp(x2 + dx, x1 + 1, Board.Columns);
        if (top)
            y1 = Math.Clamp(y1 + dy, 0, y2 - 1);
        if (bottom)
            y2 = Math.Clamp(y2 + dy, y1 + 1, Board.Rows);
        return new(x1, y1, x2 - x1, y2 - y1);
    }

    internal void StartResize(string id, Area from, Edges edges, Point press, IPointer? pointer = null)
    {
        pointer?.Capture(WidgetGrid); // the self-test has no pointer
        _resizing = pointer;
        _resize = (id, from, _board, press, edges, false);
        WidgetGrid.Cursor = CursorOf(edges);
    }

    internal void OnResizeMove(Point p)
    {
        if (_resize is not { } r)
            return;
        Vector d = p - r.Press;
        if (!r.Moved)
        {
            if (d.Length < 6)
                return;
            _resize = r with { Moved = true };
        }
        var to = Pull(
            r.From,
            r.Edges.HasFlag(Edges.Left),
            r.Edges.HasFlag(Edges.Right),
            r.Edges.HasFlag(Edges.Top),
            r.Edges.HasFlag(Edges.Bottom),
            d
        );
        // Always calculate from the starting point, otherwise the others drift when moving back and forth.
        if (to == _board.Find(r.Id) || (to == r.From ? r.Start : r.Start.Place(r.Id, to)) is not { } next)
            return;
        _board = next;
        BuildGrid();
    }

    internal void EndResize(bool keep)
    {
        if (_resize is not { } r)
            return;
        _resize = null;
        WidgetGrid.Cursor = null;
        _resizing?.Capture(null);
        _resizing = null;
        if (!r.Moved)
            return;
        if (keep)
            SaveBoard();
        else
            _board = r.Start;
        BuildGrid();
    }
}
