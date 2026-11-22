namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>Where one fund stands at one step, as that step's per-fund tab shows it.</summary>
public enum FundStepStatus
{
    /// <summary>No progress row yet, or the fund's run has not finished this step.</summary>
    NotRun,

    /// <summary>The step holds the fund's row right now.</summary>
    Running,

    /// <summary>The fund's current run got past the step — its output is stored.</summary>
    Done,

    /// <summary>The fund's last run stopped at the step with an error.</summary>
    Failed,
}
