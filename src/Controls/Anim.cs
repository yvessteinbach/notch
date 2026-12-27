using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia.Controls;

namespace Notch;

/// <summary>Small animations in step with the display. When nothing moves, nothing runs.</summary>
internal static class Anim
{
    static readonly ConditionalWeakTable<object, Dictionary<string, object>> Running = [];

    /// <summary>In the self-test and with reduced motion, everything jumps straight to its target.</summary>
    public static bool Enabled { get; set; } = true;

    /// <summary>Time that drives all movement. The screenshots replace it to render frame by frame.</summary>
    public static Func<TimeSpan> Clock { get; set; } = () => Stopwatch.GetElapsedTime(0);

    public static double EaseOut(double x) => 1 - Math.Pow(1 - x, 3);

    /// <summary>Starts an animation. A new one with the same name on the same object replaces the old one.</summary>
    public static void Run(
        TopLevel top,
        object owner,
        string name,
        double from,
        double to,
        double ms,
        Action<double> set,
        double delay = 0,
        Func<double, double>? ease = null,
        Action? done = null
    )
    {
        var mine = new object();
        Running.GetOrCreateValue(owner)[name] = mine;
        if (!Enabled || !top.IsVisible || top.PlatformImpl == null)
        {
            set(to);
            done?.Invoke();
            return;
        }
        var start = Clock();
        set(from);
        top.RequestAnimationFrame(Frame);

        void Frame(TimeSpan _)
        {
            if (!IsCurrent(owner, name, mine))
                return;
            var x = Math.Clamp(((Clock() - start).TotalMilliseconds - delay) / ms, 0, 1);
            set(from + (to - from) * (ease ?? EaseOut)(x));
            if (x < 1)
            {
                top.RequestAnimationFrame(Frame);
                return;
            }
            Stop(owner, name);
            done?.Invoke();
        }
    }

    /// <summary>Swings endlessly between -<paramref name="size"/> and +<paramref name="size"/> until <see cref="Stop"/> is called.</summary>
    public static void Swing(TopLevel top, object owner, string name, double size, double ms, Action<double> set)
    {
        if (!Enabled)
            return;
        var mine = new object();
        Running.GetOrCreateValue(owner)[name] = mine;
        var start = Clock();
        top.RequestAnimationFrame(Frame);

        void Frame(TimeSpan _)
        {
            if (!IsCurrent(owner, name, mine))
                return;
            set(-size * Math.Cos((Clock() - start).TotalMilliseconds / ms * Math.PI));
            top.RequestAnimationFrame(Frame);
        }
    }

    public static void Stop(object owner, string name)
    {
        if (Running.TryGetValue(owner, out var all))
            all.Remove(name);
    }

    static bool IsCurrent(object owner, string name, object mine) =>
        Running.TryGetValue(owner, out var all) && all.TryGetValue(name, out var now) && now == mine;
}
