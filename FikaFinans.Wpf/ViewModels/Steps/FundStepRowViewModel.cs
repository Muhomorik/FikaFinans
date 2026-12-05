using System.Diagnostics;
using System.Text.Json;
using DevExpress.Mvvm;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Application.Storage.Bank;
using FikaFinans.Application.Storage.Bank.Entities;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Pipeline;
using FikaFinans.Infrastructure.Pipeline.Json;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// One fund in a per-fund step tab's grid: the fund as the NAV source lists it, joined with
/// what its progress row says about <see cref="Step"/>. Only the tab view model writes it.
/// </summary>
/// <remarks>
/// Holds what every per-fund step shows — identity, run, status, timing, output and error.
/// A step's own row adds the columns it reads from its output in <see cref="OnOutputChanged"/>.
/// </remarks>
[DebuggerDisplay("{Isin,nq} {Status} at step {AtStepText,nq}")]
public abstract class FundStepRowViewModel : ViewModelBase
{
    /// <summary>Shown for a value the stored data does not have yet.</summary>
    public const string Unknown = "—";

    private FundStepStatus _status;
    private DateTimeOffset? _navDate;
    private PipelineRunId? _runId;
    private int? _currentStep;
    private string _lastRunText = string.Empty;
    private string _durationText = string.Empty;
    private string _outputJson = string.Empty;
    private string _errorText = string.Empty;

    protected FundStepRowViewModel(Step01Fund fund, StepId step)
    {
        ArgumentNullException.ThrowIfNull(fund);

        Step = step;
        Isin = fund.Isin.Value;
        Name = fund.Name;
        Category = fund.Category;
        LatestNavDate = fund.LatestNavDate;
        Company = fund.Company;
    }

    /// <summary>The fund's company; the signal a debug send publishes names it.</summary>
    public Company Company { get; }

    /// <summary>The step this row shows the fund's progress at.</summary>
    protected StepId Step { get; }

    /// <summary>The fund's ISIN — the row's key.</summary>
    public string Isin { get; }

    /// <summary>The display name the NAV source reports.</summary>
    public string Name { get; }

    /// <summary>The fund's category; empty when it has no metadata.</summary>
    public string Category { get; }

    /// <summary>The newest NAV date the source has.</summary>
    public DateTimeOffset LatestNavDate { get; }

    public FundStepStatus Status
    {
        get => _status;
        set
        {
            SetProperty(ref _status, value, nameof(Status));
            RaisePropertyChanged(nameof(StatusPip));
        }
    }

    /// <summary>The status as the one-character pip the step tabs already use.</summary>
    public string StatusPip => Status switch
    {
        FundStepStatus.Running => "⟳",
        FundStepStatus.Done => "✓",
        FundStepStatus.Failed => "!",
        _ => "·",
    };

    /// <summary>The trading date of the fund's current or last run.</summary>
    public DateTimeOffset? NavDate
    {
        get => _navDate;
        set
        {
            SetProperty(ref _navDate, value, nameof(NavDate));
            RaisePropertyChanged(nameof(NavDateText));
            RaisePropertyChanged(nameof(WeekText));
        }
    }

    public string NavDateText => NavDate?.ToString("yyyy-MM-dd") ?? Unknown;

    /// <summary>The run's week, derived the way step 1 derives it.</summary>
    public string WeekText => NavDate is { } date ? IsoWeek.FromDate(date).Value : Unknown;

    /// <summary>The run the fund's output belongs to; null until step 1 has stored the fund.</summary>
    public PipelineRunId? RunId
    {
        get => _runId;
        set
        {
            SetProperty(ref _runId, value, nameof(RunId));
            RaisePropertyChanged(nameof(RunIdText));
        }
    }

    public string RunIdText => string.IsNullOrEmpty(RunId?.Value) ? Unknown : RunId.Value.Value;

    /// <summary>How far the fund's run has got — the progress row's <c>CurrentStep</c>.</summary>
    public int? CurrentStep
    {
        get => _currentStep;
        set
        {
            SetProperty(ref _currentStep, value, nameof(CurrentStep));
            RaisePropertyChanged(nameof(AtStepText));
        }
    }

    public string AtStepText => CurrentStep?.ToString() ?? Unknown;

    /// <summary><c>HH:mm:ss</c> of the last live event; empty when it happened before this session.</summary>
    public string LastRunText
    {
        get => _lastRunText;
        set => SetProperty(ref _lastRunText, value, nameof(LastRunText));
    }

    public string DurationText
    {
        get => _durationText;
        set => SetProperty(ref _durationText, value, nameof(DurationText));
    }

    /// <summary>The fund's stored output at <see cref="Step"/>; empty when there is none.</summary>
    public string OutputJson
    {
        get => _outputJson;
        private set => SetProperty(ref _outputJson, value, nameof(OutputJson));
    }

    public string ErrorText
    {
        get => _errorText;
        set => SetProperty(ref _errorText, value, nameof(ErrorText));
    }

    /// <summary>
    /// Takes what the fund's progress row says about <see cref="Step"/>. Null means the fund
    /// has never run.
    /// </summary>
    public void ApplyProgress(IsinProgressStatus? row)
    {
        if (row is null)
        {
            Status = FundStepStatus.NotRun;
            return;
        }

        NavDate = row.NavDate;
        RunId = row.RunId;
        CurrentStep = row.CurrentStep;
        SetOutput(row.OutputJson);

        var atStep = row.CurrentStep == Step.Value;

        // Order matters. Failed comes before Done: a run that failed emitting has already
        // stored its output. A row that got past the step keeps its output whatever happened
        // to it later, so a failure at a later step still reads as done here.
        Status = row.State == IsinProgressState.Processing && atStep ? FundStepStatus.Running
            : row.State == IsinProgressState.Free && row.LastError is not null && atStep ? FundStepStatus.Failed
            : row.OutputJson is not null ? FundStepStatus.Done
            : FundStepStatus.NotRun;

        ErrorText = Status == FundStepStatus.Failed ? row.LastError! : string.Empty;
    }

    /// <summary>The step has started for the fund: the row shows it running from now.</summary>
    public virtual void MarkStarted(DateTimeOffset at)
    {
        Status = FundStepStatus.Running;
        CurrentStep = Step.Value;
        LastRunText = at.ToLocalTime().ToString("HH:mm:ss");
        DurationText = string.Empty;
        ErrorText = string.Empty;
    }

    /// <summary>Takes the record the step stored for this fund, serialized as the store keeps it.</summary>
    public void SetOutput(string? json)
    {
        OutputJson = json ?? string.Empty;
        OnOutputChanged(TryRead(json));
    }

    /// <summary>
    /// Lets a step's row fill the columns it reads from the output.
    /// </summary>
    /// <param name="record">The output read as a record; null when there is none or it can't be read.</param>
    protected abstract void OnOutputChanged(FundRecord? record);

    private static FundRecord? TryRead(string? json)
    {
        if (string.IsNullOrEmpty(json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<FundRecord>(json, JsonOptions.Default);
        }
        catch (JsonException)
        {
            // A record the current shape cannot read still shows as raw JSON; only the
            // columns read from it lose their value.
            return null;
        }
    }
}
