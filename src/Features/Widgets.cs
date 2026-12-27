namespace Notch;

/// <summary>A slot of the grid holds "" (empty), the id of a widget or "app|ID|NAME".</summary>
internal static class Widgets
{
    public const int Slots = Board.Slots;
    public static readonly (string Id, string Name)[] BuiltIn =
    [
        ("claude", "Claude"),
        ("chatgpt", "ChatGPT"),
        ("volume", "Volume"),
        ("date", "Date"),
        ("focus", "Focus timer"),
        ("battery", "Battery"),
        ("system", "System load"),
    ];

    public static List<string> Normalize(IEnumerable<string>? saved)
    {
        var seen = new HashSet<string>();
        var list = (saved ?? []).Take(Slots).Select(w => w != null && IsKnown(w) && seen.Add(w) ? w : "").ToList();
        while (list.Count < Slots)
            list.Add("");
        return list;
    }

    static bool IsKnown(string w) => BuiltIn.Any(b => b.Id == w) || AppOf(w) != null;

    public static string AppId(AppEntry a) => $"app|{a.Id}|{a.Name}";

    public static AppEntry? AppOf(string w) => w.Split('|', 3) is ["app", { Length: > 0 } id, var name] ? new(id, name) : null;

    public static string NameOf(string w) => AppOf(w)?.Name ?? T(BuiltIn.FirstOrDefault(b => b.Id == w).Name ?? "");
}
