using Avalonia.Threading;

namespace Notch;

public sealed class FocusTimer
{
    readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    DateTime _end;
    TimeSpan _left;

    public event Action? Changed;
    public event Action? Finished;
    public TimeSpan Total { get; private set; }
    public bool Running => _tick.IsEnabled;
    public TimeSpan Left =>
        !Running ? _left
        : _end > DateTime.UtcNow ? _end - DateTime.UtcNow
        : TimeSpan.Zero;
    public bool Active => Running || _left < Total;

    public FocusTimer(TimeSpan total)
    {
        Total = _left = total;
        _tick.Tick += (_, _) =>
        {
            if (Left > TimeSpan.Zero)
            {
                Changed?.Invoke();
                return;
            }
            _tick.Stop();
            _left = Total;
            Changed?.Invoke();
            Finished?.Invoke();
        };
    }

    public void Set(TimeSpan total)
    {
        _tick.Stop();
        Total = _left = total;
        Changed?.Invoke();
    }

    public void Reset() => Set(Total);

    public void Toggle()
    {
        if (Running)
        {
            _left = Left;
            _tick.Stop();
        }
        else
        {
            _end = DateTime.UtcNow + _left;
            _tick.Start();
        }
        Changed?.Invoke();
    }

    /// <summary>Rounded up, so 25:00 also reads 25:00 at the start.</summary>
    public string Text
    {
        get
        {
            var s = (int)Math.Ceiling(Left.TotalSeconds);
            return $"{s / 60:00}:{s % 60:00}";
        }
    }
}
