using System.Diagnostics;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Macro;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// One fund in the Step 7 tab's grid. Adds the three inputs step 7's matrix reads — signal,
/// macro alignment, and whether a catalyst was found — beside the thesis verdict, who decided
/// it, and why. Read from <c>Step07Json</c>; only the tab view model writes it.
/// </summary>
/// <remarks>
/// <c>thesis_method</c> is what the record says, not proof: a failed LLM call keeps the matrix
/// baseline under <c>llm_refinement</c>, and an overruled LLM jump is stamped <c>matrix</c>.
/// Only the log tells those apart.
/// </remarks>
[DebuggerDisplay("{Isin,nq} {Status} {ThesisText,nq}")]
public sealed class Step7FundRowViewModel : FundStepRowViewModel
{
    private SignalLabel? _signal;
    private bool _promoted;
    private Domain.Macro.MacroAlignment? _alignment;
    private FundCatalyst? _catalyst;
    private ThesisValidity? _thesis;
    private ThesisMethod? _method;
    private string? _rationale;

    public Step7FundRowViewModel(Step01Fund fund)
        : base(fund, StepId.ThesisValidator)
    {
    }

    /// <summary><c>signal</c> as step 6 passed it on; one of the matrix's three inputs.</summary>
    public SignalLabel? Signal => _signal;

    /// <summary>The signal, with ↑ when step 5 promoted it to Forming.</summary>
    public string SignalText => _signal is null ? string.Empty
        : _promoted ? $"{_signal} ↑"
        : _signal.ToString()!;

    /// <summary><c>macro_alignment</c>; one of the matrix's three inputs.</summary>
    public Domain.Macro.MacroAlignment? MacroAlignment => _alignment;

    public string MacroText => _alignment?.ToString() ?? string.Empty;

    /// <summary>
    /// <c>catalyst.name</c>; empty when step 6 found none. The matrix only asks whether there
    /// is one.
    /// </summary>
    public string CatalystName => _catalyst?.Name ?? string.Empty;

    /// <summary><c>thesis_validity</c>; sorts Valid, Partial, Invalid, then not applicable.</summary>
    public ThesisValidity? Thesis => _thesis;

    /// <summary>The verdict, with NotApplicable as "n/a".</summary>
    public string ThesisText => ThesisWord(_thesis);

    /// <summary><c>thesis_method</c>.</summary>
    public ThesisMethod? Method => _method;

    /// <summary>"matrix" or "LLM".</summary>
    public string MethodText => _method switch
    {
        ThesisMethod.Matrix => "matrix",
        ThesisMethod.LlmRefinement => "LLM",
        _ => string.Empty,
    };

    /// <summary>True when the record says the LLM refined the verdict.</summary>
    public bool IsLlmRefined => _method == ThesisMethod.LlmRefinement;

    /// <summary>
    /// <c>thesis_rationale</c>: the matrix's fixed sentence, or the LLM's own words; the Thesis
    /// column's tooltip.
    /// </summary>
    public string RationaleText => _rationale ?? string.Empty;

    /// <summary>
    /// The panel's one-line "why" — e.g. "Invalid · refined by the LLM · Weakness, Strong
    /// macro, catalyst Hormuz disruption". Empty before step 7.
    /// </summary>
    public string WhyText => _thesis is null ? string.Empty
        : $"{ThesisWord(_thesis)} · {(IsLlmRefined ? "refined by the LLM" : "matrix")} · "
          + $"{_signal?.ToString() ?? "no signal"}, "
          + $"{(_alignment is { } a ? $"{a} macro" : "no macro")}, "
          + (_catalyst is { } c ? $"catalyst {c.Name}" : "no catalyst");

    /// <summary>
    /// The fund's run has started again at step 1. Its claim writes a fresh row, which clears
    /// <c>Step07Json</c> and mints a new run id, so the row goes back to not reached.
    /// </summary>
    public void MarkRunRestarted()
    {
        Status = FundStepStatus.NotRun;
        RunId = null;
        LastRunText = string.Empty;
        DurationText = string.Empty;
        ErrorText = string.Empty;
        SetOutput(null);
    }

    protected override void OnOutputChanged(FundRecord? record)
    {
        _signal = record?.Signal;
        _promoted = record?.PromotedToForming == true;
        _alignment = record?.MacroAlignment;
        _catalyst = record?.Catalyst;
        _thesis = record?.ThesisValidity;
        _method = record?.ThesisMethod;
        _rationale = record?.ThesisRationale;

        RaisePropertyChanged(nameof(Signal));
        RaisePropertyChanged(nameof(SignalText));
        RaisePropertyChanged(nameof(MacroAlignment));
        RaisePropertyChanged(nameof(MacroText));
        RaisePropertyChanged(nameof(CatalystName));
        RaisePropertyChanged(nameof(Thesis));
        RaisePropertyChanged(nameof(ThesisText));
        RaisePropertyChanged(nameof(Method));
        RaisePropertyChanged(nameof(MethodText));
        RaisePropertyChanged(nameof(IsLlmRefined));
        RaisePropertyChanged(nameof(RationaleText));
        RaisePropertyChanged(nameof(WhyText));
    }

    private static string ThesisWord(ThesisValidity? thesis) => thesis switch
    {
        null => string.Empty,
        ThesisValidity.NotApplicable => "n/a",
        _ => thesis.ToString()!,
    };
}
