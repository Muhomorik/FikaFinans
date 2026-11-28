namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// What one rule input did in step 4's scoring, so its grid cell can say why the fund got its
/// signal. Read from the stored <c>criteria_evaluation</c> flags, never from the thresholds.
/// </summary>
public enum Step4RuleCheck
{
    /// <summary>Decided nothing on its own, or there is no score yet.</summary>
    None,

    /// <summary>Fired a sell trigger.</summary>
    SellTrigger,

    /// <summary>The one buy check a Neutral fund is missing — a Forming candidate for step 5.</summary>
    MissingBuy,
}
