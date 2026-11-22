namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>Where one fund stands at step 1, as the Step 1 tab shows it.</summary>
public enum Step1FundStatus
{
    /// <summary>No progress row yet, or one step 1 has not finished for.</summary>
    NotRun,

    /// <summary>Step 1 holds the fund's row right now.</summary>
    Running,

    /// <summary>The fund's current run got past step 1 — its output is stored.</summary>
    Done,

    /// <summary>The fund's last run stopped at step 1 with an error.</summary>
    Failed,
}
