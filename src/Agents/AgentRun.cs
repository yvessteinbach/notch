namespace Notch;

public enum RunState
{
    Idle,
    Busy,
    Waiting,
}

/// <summary>A running CLI session, no matter in which window.</summary>
public sealed record AgentRun(string Id, string Name, RunState State);
