using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Storage.Bank;
using FikaFinans.Application.Storage.Bank.Entities;

namespace FikaFinans.Application.Tests.Pipeline.Signals;

[TestFixture]
[TestOf(typeof(NavSyncStepProgress))]
public sealed class NavSyncStepProgressTests
{
    private const string Out = "{}";

    private static IsinProgressEntity Row(
        IsinProgressState state = IsinProgressState.Free,
        string? lastError = null,
        int stepsWithOutput = 0,
        bool step3Empty = true)
    {
        string? Json(int step) => step <= stepsWithOutput && !(step == 3 && step3Empty) ? Out : null;

        return new IsinProgressEntity
        {
            State = state,
            LastError = lastError,
            Step01Json = Json(1),
            Step02Json = Json(2),
            Step03Json = Json(3),
            Step04Json = Json(4),
            Step05Json = Json(5),
            Step06Json = Json(6),
            Step07Json = Json(7),
            Step08Json = Json(8),
        };
    }

    private static NavSyncStepState[] Of(params NavSyncStepState[] states) => states;

    private const NavSyncStepState D = NavSyncStepState.Done;
    private const NavSyncStepState R = NavSyncStepState.Running;
    private const NavSyncStepState F = NavSyncStepState.Failed;
    private const NavSyncStepState P = NavSyncStepState.Pending;

    [Test]
    public void From_NoRow_IsNull() => Assert.That(NavSyncStepProgress.From(null), Is.Null);

    [Test]
    public void From_FreeRowWithNoOutput_IsNull() => Assert.That(NavSyncStepProgress.From(Row()), Is.Null);

    [Test]
    public void From_FreeRowWithAllOutput_IsAllDone() =>
        Assert.That(NavSyncStepProgress.From(Row(stepsWithOutput: 8)), Is.EqualTo(Of(D, D, D, D, D, D, D, D)));

    [Test]
    public void From_Step3HasNoOutputOfItsOwn_IsStillDone() =>
        // Step 3 is universe-wide and never writes Step03Json; step 4 having output proves it ran.
        Assert.That(NavSyncStepProgress.From(Row(stepsWithOutput: 4)), Is.EqualTo(Of(D, D, D, D, P, P, P, P)));

    [Test]
    public void From_ProcessingRow_NextStepIsRunning() =>
        Assert.That(
            NavSyncStepProgress.From(Row(IsinProgressState.Processing, stepsWithOutput: 5)),
            Is.EqualTo(Of(D, D, D, D, D, R, P, P)));

    [Test]
    public void From_ProcessingRowWithNoOutputYet_FirstStepIsRunning() =>
        Assert.That(
            NavSyncStepProgress.From(Row(IsinProgressState.Processing)),
            Is.EqualTo(Of(R, P, P, P, P, P, P, P)));

    [Test]
    public void From_FreeRowWithErrorMidRun_NextStepIsFailed() =>
        Assert.That(
            NavSyncStepProgress.From(Row(lastError: "boom", stepsWithOutput: 5)),
            Is.EqualTo(Of(D, D, D, D, D, F, P, P)));

    [Test]
    public void From_FreeRowWithErrorAndNoOutput_FirstStepIsFailed() =>
        Assert.That(
            NavSyncStepProgress.From(Row(lastError: "boom")),
            Is.EqualTo(Of(F, P, P, P, P, P, P, P)));

    [Test]
    public void From_FreeRowWithOldErrorButAllOutput_IsAllDone() =>
        // LastError is kept across runs; a run that got to the end is not failed.
        Assert.That(
            NavSyncStepProgress.From(Row(lastError: "old", stepsWithOutput: 8)),
            Is.EqualTo(Of(D, D, D, D, D, D, D, D)));
}
