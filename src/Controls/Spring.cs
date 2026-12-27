namespace Notch;

/// <summary>Damped spring that can be redirected mid-movement without a jump.</summary>
internal sealed class Spring(double value)
{
    public double Value { get; private set; } = value;
    public double Target { get; set; } = value;
    double _v;

    public void Snap()
    {
        Value = Target;
        _v = 0;
    }

    public bool Step(double dt)
    {
        const double k = 380,
            c = 32;
        for (var i = 0; i < 4; i++)
        {
            var h = dt / 4;
            _v += (k * (Target - Value) - c * _v) * h;
            Value += _v * h;
        }
        if (Math.Abs(Target - Value) > 0.15 || Math.Abs(_v) > 2)
            return true;
        Snap();
        return false;
    }
}
