namespace Notch;

/// <summary>Load since the last query, 0 to 1.</summary>
internal sealed class SystemLoad
{
    (ulong Idle, ulong Total) _last = Platform.Current.CpuTimes;
    public double Cpu { get; private set; }
    public double Memory { get; private set; }

    public void Sample()
    {
        var now = Platform.Current.CpuTimes;
        if (now.Total > _last.Total && now.Total - _last.Total > Platform.Current.CpuTick)
        {
            Cpu = Math.Clamp(1 - (double)(now.Idle - _last.Idle) / (now.Total - _last.Total), 0, 1);
            _last = now;
        }
        Memory = Platform.Current.MemoryLoad;
    }
}
