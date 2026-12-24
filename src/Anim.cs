using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia.Controls;

namespace Notch;

/// <summary>Kleine Animationen im Takt des Bildschirms. Läuft nichts, kostet es auch nichts.</summary>
internal static class Anim
{
    static readonly ConditionalWeakTable<object, Dictionary<string, object>> Running = [];

    /// <summary>Im Selbsttest und bei reduzierter Bewegung springt alles direkt ans Ziel.</summary>
    public static bool Enabled { get; set; } = true;

    public static double EaseOut(double x) => 1 - Math.Pow(1 - x, 3);

    /// <summary>Startet eine Bewegung. Eine neue mit demselben Namen am selben Objekt löst die alte ab.</summary>
    public static void Run(TopLevel top, object owner, string name, double from, double to, double ms, Action<double> set, double delay = 0, Func<double, double>? ease = null, Action? done = null)
    {
        var mine = new object();
        Running.GetOrCreateValue(owner)[name] = mine;
        if (!Enabled || !top.IsVisible || top.PlatformImpl == null) { set(to); done?.Invoke(); return; }
        var clock = Stopwatch.StartNew();
        set(from);
        top.RequestAnimationFrame(Frame);

        void Frame(TimeSpan _)
        {
            if (!IsCurrent(owner, name, mine)) return;
            var x = Math.Clamp((clock.Elapsed.TotalMilliseconds - delay) / ms, 0, 1);
            set(from + (to - from) * (ease ?? EaseOut)(x));
            if (x < 1) { top.RequestAnimationFrame(Frame); return; }
            Stop(owner, name);
            done?.Invoke();
        }
    }

    /// <summary>Pendelt endlos zwischen -<paramref name="size"/> und +<paramref name="size"/>, bis <see cref="Stop"/> kommt.</summary>
    public static void Swing(TopLevel top, object owner, string name, double size, double ms, Action<double> set)
    {
        if (!Enabled) return;
        var mine = new object();
        Running.GetOrCreateValue(owner)[name] = mine;
        var clock = Stopwatch.StartNew();
        top.RequestAnimationFrame(Frame);

        void Frame(TimeSpan _)
        {
            if (!IsCurrent(owner, name, mine)) return;
            set(-size * Math.Cos(clock.Elapsed.TotalMilliseconds / ms * Math.PI));
            top.RequestAnimationFrame(Frame);
        }
    }

    public static void Stop(object owner, string name) { if (Running.TryGetValue(owner, out var all)) all.Remove(name); }
    static bool IsCurrent(object owner, string name, object mine) => Running.TryGetValue(owner, out var all) && all.TryGetValue(name, out var now) && now == mine;
}
