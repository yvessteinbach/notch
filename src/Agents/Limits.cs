namespace Notch;

/// <summary>Used share of an allowance, 0 to 1.</summary>
public readonly record struct Limit(double Used, DateTimeOffset? Resets)
{
    /// <summary>Once the limit has reset, the old value no longer applies.</summary>
    public double Now => Resets < DateTimeOffset.Now ? 0 : Math.Clamp(Used, 0, 1);
}

public sealed record Limits(Limit? Session, Limit? Week);
