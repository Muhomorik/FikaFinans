namespace FikaFinans.Application.Pipeline.Signals;

/// <summary>State of one per-fund pipeline step (1–8) for one fund in the NAV Sync overview.</summary>
public enum NavSyncStepState
{
    /// <summary>The step has produced its output.</summary>
    Done,

    /// <summary>The step a run in flight is working on.</summary>
    Running,

    /// <summary>The step the last run stopped at with an error.</summary>
    Failed,

    /// <summary>Not run yet.</summary>
    Pending,
}
