namespace Notch;

/// <summary>Occupied area of the grid, in tiles.</summary>
internal readonly record struct Area(int X, int Y, int W, int H)
{
    public int Slot => Y * Board.Columns + X;
    public bool Fits => X >= 0 && Y >= 0 && W >= 1 && H >= 1 && X + W <= Board.Columns && Y + H <= Board.Rows;

    public bool Overlaps(Area o) => X < o.X + o.W && o.X < X + W && Y < o.Y + o.H && o.Y < Y + H;

    public bool Contains(Area o) => o.X >= X && o.Y >= Y && o.X + o.W <= X + W && o.Y + o.H <= Y + H;

    public static Area At(int slot, int w = 1, int h = 1) => new(slot % Board.Columns, slot / Board.Columns, w, h);
}

/// <summary>Layout of the widgets in the 3x2 grid. Immutable, every change returns a new board.</summary>
internal sealed class Board
{
    public const int Columns = 3,
        Rows = 2,
        Slots = Columns * Rows;

    readonly (string Id, Area At)[] _items;

    Board(IEnumerable<(string, Area)> items) => _items = items.ToArray();

    public IReadOnlyList<(string Id, Area At)> Items => _items;

    /// <summary>Reads the settings. Whatever does not fit falls back to a single tile.</summary>
    public static Board Load(IEnumerable<string>? widgets, IReadOnlyDictionary<string, string>? sizes)
    {
        var slots = Widgets.Normalize(widgets);
        var items = slots.Select((id, i) => (Id: id, At: Area.At(i))).Where(x => x.Id != "").ToList();
        for (var i = 0; i < items.Count; i++)
        {
            if (
                sizes == null
                || !sizes.TryGetValue(items[i].Id, out var size)
                || size?.Split('x') is not [var a, var b]
                || !int.TryParse(a, out var w)
                || !int.TryParse(b, out var h)
            )
                continue;
            var area = Area.At(items[i].At.Slot, w, h);
            if (area.Fits && !items.Where((_, j) => j != i).Any(o => o.At.Overlaps(area)))
                items[i] = (items[i].Id, area);
        }
        return new(items);
    }

    public List<string> Ids()
    {
        var list = Enumerable.Repeat("", Slots).ToList();
        foreach (var (id, at) in _items)
            list[at.Slot] = id;
        return list;
    }

    public Dictionary<string, string> Sizes() =>
        _items.Where(x => x.At is not { W: 1, H: 1 }).ToDictionary(x => x.Id, x => $"{x.At.W}x{x.At.H}");

    public IEnumerable<int> Free() => Enumerable.Range(0, Slots).Where(s => !_items.Any(x => x.At.Overlaps(Area.At(s))));

    public Area? Find(string id) => _items.Where(x => x.Id == id).Select(x => (Area?)x.At).FirstOrDefault();

    /// <summary>Puts a new widget on a slot, "" clears it.</summary>
    public Board Set(int slot, string id)
    {
        var rest = _items.Where(x => x.Id != id && !x.At.Overlaps(Area.At(slot)));
        return new(id == "" ? rest : rest.Append((id, Area.At(slot))));
    }

    /// <summary>
    /// Moves or resizes a widget. The others keep their size and move as little as possible.
    /// Null if there is not enough room for all of them.
    /// </summary>
    public Board? Place(string id, Area to)
    {
        if (!to.Fits || Find(id) is not { } from)
            return null;
        var others = _items.Where(x => x.Id != id).ToArray();
        var now = new Area[others.Length];
        Area[]? best = null;
        var bestCost = double.MaxValue;
        Try(0, 0);
        return best == null ? null : new(others.Select((o, i) => (o.Id, best[i])).Append((id, to)));

        void Try(int i, double cost)
        {
            if (cost >= bestCost)
                return;
            if (i == others.Length)
            {
                (best, bestCost) = ((Area[])now.Clone(), cost);
                return;
            }
            var old = others[i].At;
            for (var slot = 0; slot < Slots; slot++)
            {
                var a = Area.At(slot, old.W, old.H);
                if (!a.Fits || a.Overlaps(to) || now.Take(i).Any(a.Overlaps))
                    continue;
                now[i] = a;
                // Prefer the space that was just freed, so two widgets simply swap places.
                Try(
                    i + 1,
                    cost
                        + (
                            a == old ? 0
                            : from.Contains(a) ? 1
                            : 2 + Math.Abs(a.X - old.X) + Math.Abs(a.Y - old.Y)
                        )
                );
            }
        }
    }
}
