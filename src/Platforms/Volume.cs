namespace Notch;

/// <summary>Volume of the default speaker. Follows when the system switches to another device.</summary>
internal abstract class Volume
{
    public enum Change
    {
        None,
        Level,
        Device,
    }

    public abstract bool Available { get; }
    public int Percent { get; protected set; }
    public bool Muted { get; protected set; }
    public string Device { get; protected set; } = "";

    /// <summary>Reads the current state and tells what changed since the last call. Runs every 50 ms, so it has to be fast.</summary>
    public abstract Change Sample();
    public abstract void Step(int direction);
    public abstract void ToggleMute();

    internal static string Friendly(string kind, string name)
    {
        var builtIn = new[] { "Realtek", "High Definition", "Smart Sound", "Conexant", "Cirrus" }.Any(x =>
            name.Contains(x, StringComparison.OrdinalIgnoreCase)
        );
        return name != "" && !builtIn ? name
            : kind != "" ? kind
            : T("Speakers");
    }

    /// <summary>Like the Windows keys: steps of two, and turning up unmutes.</summary>
    internal static int Next(int percent, int direction) =>
        Math.Clamp((direction > 0 ? percent / 2 + 1 : (percent + 1) / 2 - 1) * 2, 0, 100);
}
