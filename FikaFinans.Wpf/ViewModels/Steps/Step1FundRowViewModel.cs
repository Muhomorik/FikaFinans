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
/// One fund in the Step 1 tab's grid: the fund as the NAV source lists it, joined with what
/// its progress row says about step 1. Only the tab view model writes it.
/// </summary>
[DebuggerDisplay("{Isin,nq} {Status} at step {AtStepText,nq}")]
public sealed class Step1FundRowViewModel : ViewModelBase
{
    /// <summary>Shown for a value the stored data does not have yet.</summary>
    public const string Unknown = "—";

    private Step1FundStatus _status;
    private string _layer = Unknown;
    private string _held = Unknown;
    private DateTimeOffset? _navDate;
    private PipelineRunId? _runId;
    private int? _currentStep;
    private string _lastRunText = string.Empty;
    private string _durationText = string.Empty;
    private string _outputJson = string.Empty;
    private string _errorText = string.Empty;

    public Step1FundRowViewModel(Step01Fund fund)
    {
        ArgumentNullException.ThrowIfNull(fund);

        Isin = fund.Isin.Value;
        Name = fund.Name;
        Category = fund.Category;
        LatestNavDate = fund.LatestNavDate;
    }

    /// <summary>The fund's ISIN — the row's key.</summary>
    public string Isin { get; }

    /// <summary>The display name the NAV source reports.</summary>
    public string Name { get; }

    /// <summary>The fund's category; empty when it has no metadata.</summary>
    public string Category { get; }

    /// <summary>The newest NAV date the source has — what the row's debug signal sends.</summary>
    public DateTimeOffset LatestNavDate { get; }

    public Step1FundStatus Status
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
        Step1FundStatus.Running => "⟳",
        Step1FundStatus.Done => "✓",
        Step1FundStatus.Failed => "!",
        _ => "·",
    };

    /// <summary><c>core</c> or <c>active</c>, from the stored step 1 record.</summary>
    public string Layer
    {
        get => _layer;
        private set => SetProperty(ref _layer, value, nameof(Layer));
    }

    /// <summary><c>yes</c> or <c>no</c>, from the stored step 1 record.</summary>
    public string Held
    {
        get => _held;
        private set => SetProperty(ref _held, value, nameof(Held));
    }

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

    /// <summary>The run the fund's output belongs to; null until the fund loads.</summary>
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

    /// <summary>The fund's stored step 1 record; empty when there is none.</summary>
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
    /// Takes what the fund's progress row says about step 1. Null means the fund has never run.
    /// </summary>
    public void ApplyProgress(IsinProgressStatus? row)
    {
        if (row is null)
        {
            Status = Step1FundStatus.NotRun;
            return;
        }

        NavDate = row.NavDate;
        RunId = row.RunId;
        CurrentStep = row.CurrentStep;
        SetOutput(row.OutputJson);

        var atStep1 = row.CurrentStep == StepId.DataLoader.Value;

        // Order matters. Failed comes before Done: a run that failed emitting has already
        // stored its output. A row that got past step 1 keeps its output whatever happened to
        // it later, so a failure at a later step still reads as done here.
        Status = row.State == IsinProgressState.Processing && atStep1 ? Step1FundStatus.Running
            : row.State == IsinProgressState.Free && row.LastError is not null && atStep1 ? Step1FundStatus.Failed
            : row.OutputJson is not null ? Step1FundStatus.Done
            : Step1FundStatus.NotRun;

        ErrorText = Status == Step1FundStatus.Failed ? row.LastError! : string.Empty;
    }

    /// <summary>
    /// Step 1 has claimed the fund: its start clears the stored output, so the row does too.
    /// </summary>
    public void MarkStarted(DateTimeOffset at)
    {
        Status = Step1FundStatus.Running;
        CurrentStep = StepId.DataLoader.Value;
        RunId = null;
        LastRunText = at.ToLocalTime().ToString("HH:mm:ss");
        DurationText = string.Empty;
        ErrorText = string.Empty;
        SetOutput(null);
    }

    /// <summary>Takes the record step 1 stored for this fund, serialized as the store keeps it.</summary>
    public void SetOutput(string? step01Json)
    {
        OutputJson = step01Json ?? string.Empty;

        var record = TryRead(step01Json);
        Layer = record is null ? Unknown : record.Layer == FundLayer.Core ? "core" : "active";
        Held = record is null ? Unknown : record.CurrentlyHeld ? "yes" : "no";
    }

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
            // A record the current shape cannot read still shows as raw JSON; only the two
            // grid columns lose their value.
            return null;
        }
    }
}
