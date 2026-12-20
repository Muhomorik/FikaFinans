using System.Text.Json;
using AutoFixture;
using AutoFixture.AutoMoq;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Storage.Bank;
using FikaFinans.Application.Storage.Bank.Entities;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Identifiers;
using FikaFinans.Domain.Pipeline;
using FikaFinans.Domain.Portfolio;
using FikaFinans.Infrastructure.Bank.Persistence;
using FikaFinans.Infrastructure.Pipeline.Json;
using FikaFinans.Infrastructure.Pipeline.Progress;
using FikaFinans.Infrastructure.Storage.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FikaFinans.InfrastructureV2.Tests.Pipeline.Progress;

[TestFixture]
[TestOf(typeof(RepositoryBackedIsinProgressStore))]
public sealed class RepositoryBackedIsinProgressStoreTests
{
    private const string Partition = "isin-progress";
    private const string FundIsin = "LU0000000001";
    private static readonly Company TestCompany = new("TestCo");

    private static readonly DateTimeOffset Date1 = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Date2 = new(2026, 6, 5, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset StartedAt = new(2026, 6, 5, 18, 30, 0, TimeSpan.Zero);
    private static readonly PipelineRunId RunId = new("run-1");

    private IFixture _fixture = null!;
    private SqliteConnection _connection = null!;
    private SqliteIsinProgressRepository _repo = null!;

    [SetUp]
    public async Task SetUp()
    {
        _fixture = new Fixture().Customize(new AutoMoqCustomization());

        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<BankDbContext>()
            .UseSqlite(_connection)
            .Options;
        IDbContextFactory<BankDbContext> factory = new BankDbContextFactory(options);

        await using (var db = await factory.CreateDbContextAsync())
            await db.Database.EnsureCreatedAsync();

        _repo = new SqliteIsinProgressRepository(factory);
        _fixture.Inject<IIsinProgressRepository>(_repo);
    }

    [TearDown]
    public void TearDown() => _connection.Dispose();

    // ── CompleteStep08Async ───────────────────────────────────────────

    [Test]
    public async Task CompleteStep08Async_InFlightRow_FreesRowAndAdvancesAnchorToNavDate()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.CompleteStep08Async(new Isin(FundIsin));

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Free));
            Assert.That(row.ProcessingStartedAt, Is.Null);
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date2));
        });
    }

    [Test]
    public async Task CompleteStep08Async_PreviousFailure_ClearsLastErrorAndAttemptCount()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1, lastError: "old failure", attemptCount: 2);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.CompleteStep08Async(new Isin(FundIsin));

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.LastError, Is.Null);
            Assert.That(row.AttemptCount, Is.Zero);
        });
    }

    [Test]
    public async Task CompleteStep08Async_NoNavDate_KeepsAnchor()
    {
        // Arrange
        await SeedInFlightAsync(navDate: null, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.CompleteStep08Async(new Isin(FundIsin));

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.That(row!.LatestProcessedNavDate, Is.EqualTo(Date1));
    }

    [Test]
    public async Task CompleteStep08Async_InFlightRow_KeepsRunIdAndStepColumns()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.CompleteStep08Async(new Isin(FundIsin));

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.RunId, Is.EqualTo(new PipelineRunId("run-1")));
            Assert.That(row.NavDate, Is.EqualTo(Date2));
            Assert.That(row.CurrentStep, Is.EqualTo(1));
            Assert.That(row.Step01Json, Is.EqualTo("step1"));
        });
    }

    [Test]
    public async Task CompleteStep08Async_InFlightRow_RowCanBeStartedAgain()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.CompleteStep08Async(new Isin(FundIsin));
        var started = await sut.StartStep01Async(new Isin(FundIsin), Date2.AddDays(1), TestCompany);

        // Assert
        Assert.That(started, Is.Not.Null);
    }

    [Test]
    public async Task CompleteStep08Async_MissingRow_ReturnsNullAndWritesNothing()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var completed = await sut.CompleteStep08Async(new Isin(FundIsin));

        // Assert
        var rows = await _repo.QueryPartitionAsync(Partition);
        Assert.Multiple(() =>
        {
            Assert.That(completed, Is.Null);
            Assert.That(rows, Is.Empty);
        });
    }

    // ── Company on the row ────────────────────────────────────────────

    [Test]
    public async Task StartStep01Async_NewFund_StoresCompanyOnTheRow()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.StartStep01Async(new Isin(FundIsin), Date2, TestCompany);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.That(row!.Company, Is.EqualTo(TestCompany));
    }

    [Test]
    public async Task CompleteStep08Async_InFlightRow_KeepsCompany()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.CompleteStep08Async(new Isin(FundIsin));

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.That(row!.Company, Is.EqualTo(TestCompany));
    }

    [Test]
    public async Task StartStep02Async_RunHoldsRow_KeepsCompany()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.StartStep02Async(new Isin(FundIsin), RunId);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.That(row!.Company, Is.EqualTo(TestCompany));
    }

    [Test]
    public async Task SaveStep09Async_FinishedRow_KeepsCompany()
    {
        // Arrange
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.SaveStep09Async([MakeRecord("LU0000000091", rotationPairId: "rot_2026-W43_a")]);

        // Assert
        var row = await _repo.GetAsync(Partition, "LU0000000091");
        Assert.That(row!.Company, Is.EqualTo(TestCompany));
    }

    [Test]
    public async Task SaveStep10Async_FinishedRow_KeepsCompany()
    {
        // Arrange
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.SaveStep10Async(Step10RunA, MakeTrades(GeneratedA, Buy("LU0000000091", 10_000m)));

        // Assert
        var row = await _repo.GetAsync(Partition, "LU0000000091");
        Assert.That(row!.Company, Is.EqualTo(TestCompany));
    }

    // ── FailStep01Async ───────────────────────────────────────────────

    [Test]
    public async Task FailStep01Async_InFlightRow_FreesRowAndKeepsAnchor()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1, attemptCount: 1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.FailStep01Async(new Isin(FundIsin), "Step 1 exploded");

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Free));
            Assert.That(row.ProcessingStartedAt, Is.Null);
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date1),
                "a failed run must not advance the anchor, so the next signal retries the fund");
            Assert.That(row.LastError, Is.EqualTo("Step 1 exploded"));
            Assert.That(row.AttemptCount, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task FailStep01Async_InFlightRow_KeepsRunIdAndStepColumns()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.FailStep01Async(new Isin(FundIsin), "Step 1 exploded");

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.RunId, Is.EqualTo(new PipelineRunId("run-1")));
            Assert.That(row.NavDate, Is.EqualTo(Date2));
            Assert.That(row.CurrentStep, Is.EqualTo(1));
            Assert.That(row.Step01Json, Is.EqualTo("step1"));
        });
    }

    [Test]
    public async Task FailStep01Async_InFlightRow_RowCanBeStartedAgain()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.FailStep01Async(new Isin(FundIsin), "Step 1 exploded");
        var started = await sut.StartStep01Async(new Isin(FundIsin), Date2, TestCompany);

        // Assert
        Assert.That(started, Is.Not.Null);
    }

    [Test]
    public async Task FailStep01Async_MissingRow_ReturnsNullAndWritesNothing()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var failed = await sut.FailStep01Async(new Isin(FundIsin), "Step 1 exploded");

        // Assert
        var rows = await _repo.QueryPartitionAsync(Partition);
        Assert.Multiple(() =>
        {
            Assert.That(failed, Is.Null);
            Assert.That(rows, Is.Empty);
        });
    }

    [Test]
    public async Task FailStep01Async_EmptyError_ThrowsArgumentException()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => sut.FailStep01Async(new Isin(FundIsin), string.Empty));
    }

    // ── StartStep02Async ──────────────────────────────────────────────

    [Test]
    public async Task StartStep02Async_InFlightSameRun_MovesCurrentStepTo2()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var started = await sut.StartStep02Async(new Isin(FundIsin), RunId);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Not.Null);
            Assert.That(row!.CurrentStep, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task StartStep02Async_InFlightSameRun_KeepsEverythingElse()
    {
        // Arrange — unlike step 1's start, this one must not clear the row: step 1's
        // output is step 2's input, and the start time belongs to the run, not the step.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1, lastError: "old failure", attemptCount: 1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.StartStep02Async(new Isin(FundIsin), RunId);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Processing));
            Assert.That(row.RunId, Is.EqualTo(RunId));
            Assert.That(row.NavDate, Is.EqualTo(Date2));
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date1));
            Assert.That(row.ProcessingStartedAt, Is.EqualTo(StartedAt));
            Assert.That(row.LastError, Is.EqualTo("old failure"));
            Assert.That(row.AttemptCount, Is.EqualTo(1));
            Assert.That(row.Step01Json, Is.EqualTo("step1"));
        });
    }

    [Test]
    public async Task StartStep02Async_DifferentRunId_ReturnsNullAndLeavesRowAlone()
    {
        // Arrange — a late signal: a newer run has started step 1 on the fund since.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var started = await sut.StartStep02Async(new Isin(FundIsin), new PipelineRunId("older-run"));

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Null);
            Assert.That(row!.CurrentStep, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task StartStep02Async_RowFree_ReturnsNullAndLeavesRowAlone()
    {
        // Arrange — the run already ended, so a signal from it is late too.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.FailStep01Async(new Isin(FundIsin), "Step 1 exploded");

        // Act
        var started = await sut.StartStep02Async(new Isin(FundIsin), RunId);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Null);
            Assert.That(row!.CurrentStep, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task StartStep02Async_MissingRow_ReturnsNullAndWritesNothing()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var started = await sut.StartStep02Async(new Isin(FundIsin), RunId);

        // Assert
        var rows = await _repo.QueryPartitionAsync(Partition);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Null);
            Assert.That(rows, Is.Empty);
        });
    }

    [Test]
    public async Task StartStep02Async_EmptyRunId_ThrowsArgumentException()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => sut.StartStep02Async(new Isin(FundIsin), new PipelineRunId(string.Empty)));
    }

    // ── FailStep02Async ───────────────────────────────────────────────

    [Test]
    public async Task FailStep02Async_InFlightRow_FreesRowAndKeepsAnchor()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.FailStep02Async(new Isin(FundIsin), "Step 2 exploded");

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Free));
            Assert.That(row.ProcessingStartedAt, Is.Null);
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date1));
            Assert.That(row.LastError, Is.EqualTo("Step 2 exploded"));
            Assert.That(row.AttemptCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task FailStep02Async_EmptyError_ThrowsArgumentException()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => sut.FailStep02Async(new Isin(FundIsin), string.Empty));
    }

    // ── ListOrphanedStep01Async / ListOrphanedStep02Async ─────────────

    private static readonly DateTimeOffset SessionStart = new(2026, 6, 6, 9, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task ListOrphanedStep01Async_StartedBeforeSession_ReturnsRow()
    {
        // Arrange
        await SeedRowAsync("LU0000000011", IsinProgressState.Processing, step: 1, startedAt: SessionStart.AddHours(-1));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var orphaned = await sut.ListOrphanedStep01Async(SessionStart);

        // Assert
        Assert.That(orphaned.Select(r => r.Isin), Is.EqualTo(new[] { "LU0000000011" }));
    }

    [Test]
    public async Task ListOrphanedStep01Async_StartedDuringSession_LeavesItOut()
    {
        // Arrange — may genuinely be running right now.
        await SeedRowAsync("LU0000000012", IsinProgressState.Processing, step: 1, startedAt: SessionStart.AddMinutes(5));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var orphaned = await sut.ListOrphanedStep01Async(SessionStart);

        // Assert
        Assert.That(orphaned, Is.Empty);
    }

    [Test]
    public async Task ListOrphanedStep01Async_AtStep2_LeavesItOut()
    {
        // Arrange — step 2's tab recovers that one.
        await SeedRowAsync("LU0000000013", IsinProgressState.Processing, step: 2, startedAt: SessionStart.AddHours(-1));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var orphaned = await sut.ListOrphanedStep01Async(SessionStart);

        // Assert
        Assert.That(orphaned, Is.Empty);
    }

    [Test]
    public async Task ListOrphanedStep01Async_Free_LeavesItOut()
    {
        // Arrange
        await SeedRowAsync("LU0000000014", IsinProgressState.Free, step: 1, startedAt: null);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var orphaned = await sut.ListOrphanedStep01Async(SessionStart);

        // Assert
        Assert.That(orphaned, Is.Empty);
    }

    [Test]
    public async Task ListOrphanedStep01Async_ProcessingWithoutStartTime_ReturnsRow()
    {
        // Arrange — every path that marks a row processing stamps the time, so a missing
        // one cannot come from this session; leaving it out would lock the fund for good.
        await SeedRowAsync("LU0000000015", IsinProgressState.Processing, step: 1, startedAt: null);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var orphaned = await sut.ListOrphanedStep01Async(SessionStart);

        // Assert
        Assert.That(orphaned.Select(r => r.Isin), Is.EqualTo(new[] { "LU0000000015" }));
    }

    [Test]
    public async Task ListOrphanedStep01Async_NoRows_ReturnsEmpty()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var orphaned = await sut.ListOrphanedStep01Async(SessionStart);

        // Assert
        Assert.That(orphaned, Is.Empty);
    }

    [Test]
    public async Task ListOrphanedStep02Async_MixedRows_ReturnsOnlyStep2RunsStartedBeforeSession()
    {
        // Arrange
        await SeedRowAsync("LU0000000021", IsinProgressState.Processing, step: 2, startedAt: SessionStart.AddHours(-1));
        await SeedRowAsync("LU0000000022", IsinProgressState.Processing, step: 1, startedAt: SessionStart.AddHours(-1));
        await SeedRowAsync("LU0000000023", IsinProgressState.Processing, step: 2, startedAt: SessionStart.AddMinutes(5));
        await SeedRowAsync("LU0000000024", IsinProgressState.Free, step: 2, startedAt: null);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var orphaned = await sut.ListOrphanedStep02Async(SessionStart);

        // Assert
        Assert.That(orphaned.Select(r => r.Isin), Is.EqualTo(new[] { "LU0000000021" }));
    }

    // ── ListStatusAsync ───────────────────────────────────────────────

    [Test]
    public async Task ListStatusAsync_MixedRows_ReturnsEveryRowWhateverItsStateOrStep()
    {
        // Arrange — a status view shows every fund, not only the ones a step would act on.
        await SeedRowAsync("LU0000000031", IsinProgressState.Processing, step: 1, startedAt: SessionStart);
        await SeedRowAsync("LU0000000032", IsinProgressState.Free, step: 4, startedAt: null);
        await SeedRowAsync("LU0000000033", IsinProgressState.Free, step: 8, startedAt: null);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var rows = await sut.ListStatusAsync(StepId.DataLoader);

        // Assert
        Assert.That(
            rows.Select(r => (r.Isin, r.State, r.CurrentStep, r.ProcessingStartedAt)).OrderBy(r => r.Isin),
            Is.EqualTo(new (string, IsinProgressState, int, DateTimeOffset?)[]
            {
                ("LU0000000031", IsinProgressState.Processing, 1, SessionStart),
                ("LU0000000032", IsinProgressState.Free, 4, null),
                ("LU0000000033", IsinProgressState.Free, 8, null),
            }));
    }

    [Test]
    public async Task ListStatusAsync_Step1_CarriesStep01JsonAsOutput()
    {
        // Arrange — the view reads the fund's step output off the row it already has.
        var step01Json = JsonSerializer.Serialize(MakeRecord(FundIsin), JsonOptions.Default);
        await _repo.UpsertAsync(new IsinProgressEntity
        {
            PartitionKey = Partition,
            RowKey = FundIsin,
            Isin = FundIsin,
            State = IsinProgressState.Free,
            RunId = RunId,
            NavDate = Date2,
            CurrentStep = 1,
            Step01Json = step01Json,
        });
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var rows = await sut.ListStatusAsync(StepId.DataLoader);

        // Assert
        Assert.That(rows.Single().OutputJson, Is.EqualTo(step01Json));
    }

    [Test]
    public async Task ListStatusAsync_Step2_CarriesStep02JsonNotStep01Json()
    {
        // Arrange — a fund past step 2 holds both; the step 2 view wants its own.
        await _repo.UpsertAsync(new IsinProgressEntity
        {
            PartitionKey = Partition,
            RowKey = FundIsin,
            Isin = FundIsin,
            State = IsinProgressState.Free,
            RunId = RunId,
            NavDate = Date2,
            CurrentStep = 2,
            Step01Json = "step1",
            Step02Json = "step2",
        });
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var rows = await sut.ListStatusAsync(StepId.MetricsCalculator);

        // Assert
        Assert.That(rows.Single().OutputJson, Is.EqualTo("step2"));
    }

    [Test]
    public async Task ListStatusAsync_FailedRow_CarriesEveryStatusColumn()
    {
        // Arrange — the projection must not drop a column the view reads.
        await _repo.UpsertAsync(new IsinProgressEntity
        {
            PartitionKey = Partition,
            RowKey = FundIsin,
            Isin = FundIsin,
            State = IsinProgressState.Free,
            RunId = RunId,
            NavDate = Date2,
            CurrentStep = 1,
            LatestProcessedNavDate = Date1,
            LastError = "metadata read failed",
            AttemptCount = 2,
            Step08Json = "not part of a status",
        });
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var row = (await sut.ListStatusAsync(StepId.DataLoader)).Single();

        // Assert
        Assert.That(
            (row.RunId, row.NavDate, row.LatestProcessedNavDate, row.LastError, row.AttemptCount),
            Is.EqualTo(((PipelineRunId?)RunId, (DateTimeOffset?)Date2, (DateTimeOffset?)Date1, (string?)"metadata read failed", 2)));
    }

    [Test]
    public async Task ListStatusAsync_NoRows_ReturnsEmpty()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var rows = await sut.ListStatusAsync(StepId.DataLoader);

        // Assert
        Assert.That(rows, Is.Empty);
    }

    // ── StartStep03Async ──────────────────────────────────────────────

    [Test]
    public async Task StartStep03Async_InFlightSameRunAtStep2_MovesCurrentStepTo3()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.StartStep02Async(new Isin(FundIsin), RunId);

        // Act
        var started = await sut.StartStep03Async(new Isin(FundIsin), RunId);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Not.Null);
            Assert.That(row!.CurrentStep, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task StartStep03Async_InFlightSameRun_KeepsEverythingElse()
    {
        // Arrange — step 2's output is step 3's input, so nothing is cleared.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1, lastError: "old failure", attemptCount: 1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.StartStep03Async(new Isin(FundIsin), RunId);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Processing));
            Assert.That(row.RunId, Is.EqualTo(RunId));
            Assert.That(row.NavDate, Is.EqualTo(Date2));
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date1));
            Assert.That(row.ProcessingStartedAt, Is.EqualTo(StartedAt));
            Assert.That(row.LastError, Is.EqualTo("old failure"));
            Assert.That(row.AttemptCount, Is.EqualTo(1));
            Assert.That(row.Step01Json, Is.EqualTo("step1"));
        });
    }

    [Test]
    public async Task StartStep03Async_DifferentRunId_ReturnsNullAndLeavesRowAlone()
    {
        // Arrange — a late signal: a newer run has started step 1 on the fund since.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var started = await sut.StartStep03Async(new Isin(FundIsin), new PipelineRunId("older-run"));

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Null);
            Assert.That(row!.CurrentStep, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task StartStep03Async_RowFree_ReturnsNull()
    {
        // Arrange — the run already ended, so a signal from it is late too.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.FailStep02Async(new Isin(FundIsin), "Step 2 exploded");

        // Act
        var started = await sut.StartStep03Async(new Isin(FundIsin), RunId);

        // Assert
        Assert.That(started, Is.Null);
    }

    [Test]
    public async Task StartStep03Async_MissingRow_ReturnsNullAndWritesNothing()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var started = await sut.StartStep03Async(new Isin(FundIsin), RunId);

        // Assert
        var rows = await _repo.QueryPartitionAsync(Partition);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Null);
            Assert.That(rows, Is.Empty);
        });
    }

    [Test]
    public async Task StartStep03Async_EmptyRunId_ThrowsArgumentException()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => sut.StartStep03Async(new Isin(FundIsin), new PipelineRunId(string.Empty)));
    }

    // ── FailStep03Async ───────────────────────────────────────────────

    [Test]
    public async Task FailStep03Async_InFlightRow_FreesRowAndKeepsAnchor()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.FailStep03Async(new Isin(FundIsin), "no analytics reports for 2026-W23");

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Free));
            Assert.That(row.ProcessingStartedAt, Is.Null);
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date1));
            Assert.That(row.LastError, Is.EqualTo("no analytics reports for 2026-W23"));
            Assert.That(row.AttemptCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task FailStep03Async_EmptyError_ThrowsArgumentException()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => sut.FailStep03Async(new Isin(FundIsin), string.Empty));
    }

    // ── ListOrphanedStep03Async ───────────────────────────────────────

    [Test]
    public async Task ListOrphanedStep03Async_MixedRows_ReturnsOnlyStep3RunsStartedBeforeSession()
    {
        // Arrange
        await SeedRowAsync("LU0000000031", IsinProgressState.Processing, step: 3, startedAt: SessionStart.AddHours(-1));
        await SeedRowAsync("LU0000000032", IsinProgressState.Processing, step: 2, startedAt: SessionStart.AddHours(-1));
        await SeedRowAsync("LU0000000033", IsinProgressState.Processing, step: 3, startedAt: SessionStart.AddMinutes(5));
        await SeedRowAsync("LU0000000034", IsinProgressState.Free, step: 3, startedAt: null);
        await SeedRowAsync("LU0000000035", IsinProgressState.Processing, step: 3, startedAt: null);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var orphaned = await sut.ListOrphanedStep03Async(SessionStart);

        // Assert
        Assert.That(orphaned.Select(r => r.Isin), Is.EquivalentTo(new[] { "LU0000000031", "LU0000000035" }));
    }

    // ── StartStep04Async ──────────────────────────────────────────────

    [Test]
    public async Task StartStep04Async_InFlightSameRunAtStep3_MovesCurrentStepTo4()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.StartStep03Async(new Isin(FundIsin), RunId);

        // Act
        var started = await sut.StartStep04Async(new Isin(FundIsin), RunId);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Not.Null);
            Assert.That(row!.CurrentStep, Is.EqualTo(4));
        });
    }

    [Test]
    public async Task StartStep04Async_InFlightSameRun_KeepsEverythingElse()
    {
        // Arrange — step 3's output is step 4's input, so nothing is cleared.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1, lastError: "old failure", attemptCount: 1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.StartStep04Async(new Isin(FundIsin), RunId);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Processing));
            Assert.That(row.RunId, Is.EqualTo(RunId));
            Assert.That(row.NavDate, Is.EqualTo(Date2));
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date1));
            Assert.That(row.ProcessingStartedAt, Is.EqualTo(StartedAt));
            Assert.That(row.LastError, Is.EqualTo("old failure"));
            Assert.That(row.AttemptCount, Is.EqualTo(1));
            Assert.That(row.Step01Json, Is.EqualTo("step1"));
        });
    }

    [Test]
    public async Task StartStep04Async_DifferentRunId_ReturnsNullAndLeavesRowAlone()
    {
        // Arrange — a late signal: a newer run has started step 1 on the fund since.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var started = await sut.StartStep04Async(new Isin(FundIsin), new PipelineRunId("older-run"));

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Null);
            Assert.That(row!.CurrentStep, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task StartStep04Async_RowFree_ReturnsNull()
    {
        // Arrange — the run already ended, so a signal from it is late too.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.FailStep03Async(new Isin(FundIsin), "Step 3 exploded");

        // Act
        var started = await sut.StartStep04Async(new Isin(FundIsin), RunId);

        // Assert
        Assert.That(started, Is.Null);
    }

    [Test]
    public async Task StartStep04Async_MissingRow_ReturnsNullAndWritesNothing()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var started = await sut.StartStep04Async(new Isin(FundIsin), RunId);

        // Assert
        var rows = await _repo.QueryPartitionAsync(Partition);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Null);
            Assert.That(rows, Is.Empty);
        });
    }

    [Test]
    public async Task StartStep04Async_EmptyRunId_ThrowsArgumentException()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => sut.StartStep04Async(new Isin(FundIsin), new PipelineRunId(string.Empty)));
    }

    // ── FailStep04Async ───────────────────────────────────────────────

    [Test]
    public async Task FailStep04Async_InFlightRow_FreesRowAndKeepsAnchor()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.FailStep04Async(new Isin(FundIsin), "Step 3 stored no record");

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Free));
            Assert.That(row.ProcessingStartedAt, Is.Null);
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date1));
            Assert.That(row.LastError, Is.EqualTo("Step 3 stored no record"));
            Assert.That(row.AttemptCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task FailStep04Async_EmptyError_ThrowsArgumentException()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => sut.FailStep04Async(new Isin(FundIsin), string.Empty));
    }

    // ── ListOrphanedStep04Async ───────────────────────────────────────

    [Test]
    public async Task ListOrphanedStep04Async_MixedRows_ReturnsOnlyStep4RunsStartedBeforeSession()
    {
        // Arrange
        await SeedRowAsync("LU0000000041", IsinProgressState.Processing, step: 4, startedAt: SessionStart.AddHours(-1));
        await SeedRowAsync("LU0000000042", IsinProgressState.Processing, step: 3, startedAt: SessionStart.AddHours(-1));
        await SeedRowAsync("LU0000000043", IsinProgressState.Processing, step: 4, startedAt: SessionStart.AddMinutes(5));
        await SeedRowAsync("LU0000000044", IsinProgressState.Free, step: 4, startedAt: null);
        await SeedRowAsync("LU0000000045", IsinProgressState.Processing, step: 4, startedAt: null);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var orphaned = await sut.ListOrphanedStep04Async(SessionStart);

        // Assert
        Assert.That(orphaned.Select(r => r.Isin), Is.EquivalentTo(new[] { "LU0000000041", "LU0000000045" }));
    }

    // ── StartStep05Async ──────────────────────────────────────────────

    [Test]
    public async Task StartStep05Async_InFlightSameRunAtStep4_MovesCurrentStepTo5()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.StartStep04Async(new Isin(FundIsin), RunId);

        // Act
        var started = await sut.StartStep05Async(new Isin(FundIsin), RunId);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Not.Null);
            Assert.That(row!.CurrentStep, Is.EqualTo(5));
        });
    }

    [Test]
    public async Task StartStep05Async_InFlightSameRun_KeepsEverythingElse()
    {
        // Arrange — step 4's output is step 5's input, so nothing is cleared.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1, lastError: "old failure", attemptCount: 1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.StartStep05Async(new Isin(FundIsin), RunId);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Processing));
            Assert.That(row.RunId, Is.EqualTo(RunId));
            Assert.That(row.NavDate, Is.EqualTo(Date2));
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date1));
            Assert.That(row.ProcessingStartedAt, Is.EqualTo(StartedAt));
            Assert.That(row.LastError, Is.EqualTo("old failure"));
            Assert.That(row.AttemptCount, Is.EqualTo(1));
            Assert.That(row.Step01Json, Is.EqualTo("step1"));
        });
    }

    [Test]
    public async Task StartStep05Async_DifferentRunId_ReturnsNullAndLeavesRowAlone()
    {
        // Arrange — a late signal: a newer run has started step 1 on the fund since.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var started = await sut.StartStep05Async(new Isin(FundIsin), new PipelineRunId("older-run"));

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Null);
            Assert.That(row!.CurrentStep, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task StartStep05Async_RowFree_ReturnsNull()
    {
        // Arrange — the run already ended, so a signal from it is late too.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.FailStep04Async(new Isin(FundIsin), "Step 4 exploded");

        // Act
        var started = await sut.StartStep05Async(new Isin(FundIsin), RunId);

        // Assert
        Assert.That(started, Is.Null);
    }

    [Test]
    public async Task StartStep05Async_MissingRow_ReturnsNullAndWritesNothing()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var started = await sut.StartStep05Async(new Isin(FundIsin), RunId);

        // Assert
        var rows = await _repo.QueryPartitionAsync(Partition);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Null);
            Assert.That(rows, Is.Empty);
        });
    }

    [Test]
    public async Task StartStep05Async_EmptyRunId_ThrowsArgumentException()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => sut.StartStep05Async(new Isin(FundIsin), new PipelineRunId(string.Empty)));
    }

    // ── FailStep05Async ───────────────────────────────────────────────

    [Test]
    public async Task FailStep05Async_InFlightRow_FreesRowAndKeepsAnchor()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.FailStep05Async(new Isin(FundIsin), "no macro context for 2026-W23 or earlier");

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Free));
            Assert.That(row.ProcessingStartedAt, Is.Null);
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date1));
            Assert.That(row.LastError, Is.EqualTo("no macro context for 2026-W23 or earlier"));
            Assert.That(row.AttemptCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task FailStep05Async_EmptyError_ThrowsArgumentException()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => sut.FailStep05Async(new Isin(FundIsin), string.Empty));
    }

    // ── ListOrphanedStep05Async ───────────────────────────────────────

    [Test]
    public async Task ListOrphanedStep05Async_MixedRows_ReturnsOnlyStep5RunsStartedBeforeSession()
    {
        // Arrange
        await SeedRowAsync("LU0000000051", IsinProgressState.Processing, step: 5, startedAt: SessionStart.AddHours(-1));
        await SeedRowAsync("LU0000000052", IsinProgressState.Processing, step: 4, startedAt: SessionStart.AddHours(-1));
        await SeedRowAsync("LU0000000053", IsinProgressState.Processing, step: 5, startedAt: SessionStart.AddMinutes(5));
        await SeedRowAsync("LU0000000054", IsinProgressState.Free, step: 5, startedAt: null);
        await SeedRowAsync("LU0000000055", IsinProgressState.Processing, step: 5, startedAt: null);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var orphaned = await sut.ListOrphanedStep05Async(SessionStart);

        // Assert
        Assert.That(orphaned.Select(r => r.Isin), Is.EquivalentTo(new[] { "LU0000000051", "LU0000000055" }));
    }

    // ── StartStep06Async ──────────────────────────────────────────────

    [Test]
    public async Task StartStep06Async_InFlightSameRunAtStep5_MovesCurrentStepTo6()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.StartStep05Async(new Isin(FundIsin), RunId);

        // Act
        var started = await sut.StartStep06Async(new Isin(FundIsin), RunId);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Not.Null);
            Assert.That(row!.CurrentStep, Is.EqualTo(6));
        });
    }

    [Test]
    public async Task StartStep06Async_InFlightSameRun_KeepsEverythingElse()
    {
        // Arrange — step 5's output is step 6's input, so nothing is cleared.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1, lastError: "old failure", attemptCount: 1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.StartStep06Async(new Isin(FundIsin), RunId);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Processing));
            Assert.That(row.RunId, Is.EqualTo(RunId));
            Assert.That(row.NavDate, Is.EqualTo(Date2));
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date1));
            Assert.That(row.ProcessingStartedAt, Is.EqualTo(StartedAt));
            Assert.That(row.LastError, Is.EqualTo("old failure"));
            Assert.That(row.AttemptCount, Is.EqualTo(1));
            Assert.That(row.Step01Json, Is.EqualTo("step1"));
        });
    }

    [Test]
    public async Task StartStep06Async_DifferentRunId_ReturnsNullAndLeavesRowAlone()
    {
        // Arrange — a late signal: a newer run has started step 1 on the fund since.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var started = await sut.StartStep06Async(new Isin(FundIsin), new PipelineRunId("older-run"));

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Null);
            Assert.That(row!.CurrentStep, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task StartStep06Async_RowFree_ReturnsNull()
    {
        // Arrange — the run already ended, so a signal from it is late too.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.FailStep05Async(new Isin(FundIsin), "Step 5 exploded");

        // Act
        var started = await sut.StartStep06Async(new Isin(FundIsin), RunId);

        // Assert
        Assert.That(started, Is.Null);
    }

    [Test]
    public async Task StartStep06Async_MissingRow_ReturnsNullAndWritesNothing()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var started = await sut.StartStep06Async(new Isin(FundIsin), RunId);

        // Assert
        var rows = await _repo.QueryPartitionAsync(Partition);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Null);
            Assert.That(rows, Is.Empty);
        });
    }

    [Test]
    public async Task StartStep06Async_EmptyRunId_ThrowsArgumentException()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => sut.StartStep06Async(new Isin(FundIsin), new PipelineRunId(string.Empty)));
    }

    // ── FailStep06Async ───────────────────────────────────────────────

    [Test]
    public async Task FailStep06Async_InFlightRow_FreesRowAndKeepsAnchor()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.FailStep06Async(new Isin(FundIsin), "no macro context for 2026-W23 or earlier");

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Free));
            Assert.That(row.ProcessingStartedAt, Is.Null);
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date1));
            Assert.That(row.LastError, Is.EqualTo("no macro context for 2026-W23 or earlier"));
            Assert.That(row.AttemptCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task FailStep06Async_EmptyError_ThrowsArgumentException()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => sut.FailStep06Async(new Isin(FundIsin), string.Empty));
    }

    // ── ListOrphanedStep06Async ───────────────────────────────────────

    [Test]
    public async Task ListOrphanedStep06Async_MixedRows_ReturnsOnlyStep6RunsStartedBeforeSession()
    {
        // Arrange
        await SeedRowAsync("LU0000000061", IsinProgressState.Processing, step: 6, startedAt: SessionStart.AddHours(-1));
        await SeedRowAsync("LU0000000062", IsinProgressState.Processing, step: 5, startedAt: SessionStart.AddHours(-1));
        await SeedRowAsync("LU0000000063", IsinProgressState.Processing, step: 6, startedAt: SessionStart.AddMinutes(5));
        await SeedRowAsync("LU0000000064", IsinProgressState.Free, step: 6, startedAt: null);
        await SeedRowAsync("LU0000000065", IsinProgressState.Processing, step: 6, startedAt: null);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var orphaned = await sut.ListOrphanedStep06Async(SessionStart);

        // Assert
        Assert.That(orphaned.Select(r => r.Isin), Is.EquivalentTo(new[] { "LU0000000061", "LU0000000065" }));
    }

    // ── StartStep07Async ──────────────────────────────────────────────

    [Test]
    public async Task StartStep07Async_InFlightSameRunAtStep6_MovesCurrentStepTo7()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.StartStep06Async(new Isin(FundIsin), RunId);

        // Act
        var started = await sut.StartStep07Async(new Isin(FundIsin), RunId);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Not.Null);
            Assert.That(row!.CurrentStep, Is.EqualTo(7));
        });
    }

    [Test]
    public async Task StartStep07Async_InFlightSameRun_KeepsEverythingElse()
    {
        // Arrange — step 6's output is step 7's input, so nothing is cleared.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1, lastError: "old failure", attemptCount: 1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.StartStep07Async(new Isin(FundIsin), RunId);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Processing));
            Assert.That(row.RunId, Is.EqualTo(RunId));
            Assert.That(row.NavDate, Is.EqualTo(Date2));
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date1));
            Assert.That(row.ProcessingStartedAt, Is.EqualTo(StartedAt));
            Assert.That(row.LastError, Is.EqualTo("old failure"));
            Assert.That(row.AttemptCount, Is.EqualTo(1));
            Assert.That(row.Step01Json, Is.EqualTo("step1"));
        });
    }

    [Test]
    public async Task StartStep07Async_DifferentRunId_ReturnsNullAndLeavesRowAlone()
    {
        // Arrange — a late signal: a newer run has started step 1 on the fund since.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var started = await sut.StartStep07Async(new Isin(FundIsin), new PipelineRunId("older-run"));

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Null);
            Assert.That(row!.CurrentStep, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task StartStep07Async_RowFree_ReturnsNull()
    {
        // Arrange — the run already ended, so a signal from it is late too.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.FailStep06Async(new Isin(FundIsin), "Step 6 exploded");

        // Act
        var started = await sut.StartStep07Async(new Isin(FundIsin), RunId);

        // Assert
        Assert.That(started, Is.Null);
    }

    [Test]
    public async Task StartStep07Async_MissingRow_ReturnsNullAndWritesNothing()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var started = await sut.StartStep07Async(new Isin(FundIsin), RunId);

        // Assert
        var rows = await _repo.QueryPartitionAsync(Partition);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Null);
            Assert.That(rows, Is.Empty);
        });
    }

    [Test]
    public async Task StartStep07Async_EmptyRunId_ThrowsArgumentException()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => sut.StartStep07Async(new Isin(FundIsin), new PipelineRunId(string.Empty)));
    }

    // ── FailStep07Async ───────────────────────────────────────────────

    [Test]
    public async Task FailStep07Async_InFlightRow_FreesRowAndKeepsAnchor()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.FailStep07Async(new Isin(FundIsin), "no step 6 output for run");

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Free));
            Assert.That(row.ProcessingStartedAt, Is.Null);
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date1));
            Assert.That(row.LastError, Is.EqualTo("no step 6 output for run"));
            Assert.That(row.AttemptCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task FailStep07Async_EmptyError_ThrowsArgumentException()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => sut.FailStep07Async(new Isin(FundIsin), string.Empty));
    }

    // ── ListOrphanedStep07Async ───────────────────────────────────────

    [Test]
    public async Task ListOrphanedStep07Async_MixedRows_ReturnsOnlyStep7RunsStartedBeforeSession()
    {
        // Arrange
        await SeedRowAsync("LU0000000071", IsinProgressState.Processing, step: 7, startedAt: SessionStart.AddHours(-1));
        await SeedRowAsync("LU0000000072", IsinProgressState.Processing, step: 6, startedAt: SessionStart.AddHours(-1));
        await SeedRowAsync("LU0000000073", IsinProgressState.Processing, step: 7, startedAt: SessionStart.AddMinutes(5));
        await SeedRowAsync("LU0000000074", IsinProgressState.Free, step: 7, startedAt: null);
        await SeedRowAsync("LU0000000075", IsinProgressState.Processing, step: 7, startedAt: null);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var orphaned = await sut.ListOrphanedStep07Async(SessionStart);

        // Assert
        Assert.That(orphaned.Select(r => r.Isin), Is.EquivalentTo(new[] { "LU0000000071", "LU0000000075" }));
    }

    // ── StartStep08Async ──────────────────────────────────────────────

    [Test]
    public async Task StartStep08Async_InFlightSameRunAtStep7_MovesCurrentStepTo8()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.StartStep07Async(new Isin(FundIsin), RunId);

        // Act
        var started = await sut.StartStep08Async(new Isin(FundIsin), RunId);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Not.Null);
            Assert.That(row!.CurrentStep, Is.EqualTo(8));
        });
    }

    [Test]
    public async Task StartStep08Async_InFlightSameRun_KeepsEverythingElse()
    {
        // Arrange — step 7's output is step 8's input, so nothing is cleared.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1, lastError: "old failure", attemptCount: 1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.StartStep08Async(new Isin(FundIsin), RunId);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Processing));
            Assert.That(row.RunId, Is.EqualTo(RunId));
            Assert.That(row.NavDate, Is.EqualTo(Date2));
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date1));
            Assert.That(row.ProcessingStartedAt, Is.EqualTo(StartedAt));
            Assert.That(row.LastError, Is.EqualTo("old failure"));
            Assert.That(row.AttemptCount, Is.EqualTo(1));
            Assert.That(row.Step01Json, Is.EqualTo("step1"));
        });
    }

    [Test]
    public async Task StartStep08Async_DifferentRunId_ReturnsNullAndLeavesRowAlone()
    {
        // Arrange — a late signal: a newer run has started step 1 on the fund since.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var started = await sut.StartStep08Async(new Isin(FundIsin), new PipelineRunId("older-run"));

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Null);
            Assert.That(row!.CurrentStep, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task StartStep08Async_RowFree_ReturnsNull()
    {
        // Arrange — the run already ended, so a signal from it is late too.
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.FailStep07Async(new Isin(FundIsin), "Step 7 exploded");

        // Act
        var started = await sut.StartStep08Async(new Isin(FundIsin), RunId);

        // Assert
        Assert.That(started, Is.Null);
    }

    [Test]
    public async Task StartStep08Async_MissingRow_ReturnsNullAndWritesNothing()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var started = await sut.StartStep08Async(new Isin(FundIsin), RunId);

        // Assert
        var rows = await _repo.QueryPartitionAsync(Partition);
        Assert.Multiple(() =>
        {
            Assert.That(started, Is.Null);
            Assert.That(rows, Is.Empty);
        });
    }

    [Test]
    public async Task StartStep08Async_EmptyRunId_ThrowsArgumentException()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => sut.StartStep08Async(new Isin(FundIsin), new PipelineRunId(string.Empty)));
    }

    // ── FailStep08Async ───────────────────────────────────────────────

    [Test]
    public async Task FailStep08Async_InFlightRow_FreesRowAndKeepsAnchor()
    {
        // Arrange
        await SeedInFlightAsync(navDate: Date2, anchor: Date1);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.FailStep08Async(new Isin(FundIsin), "no step 7 output for run");

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Free));
            Assert.That(row.ProcessingStartedAt, Is.Null);
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date1));
            Assert.That(row.LastError, Is.EqualTo("no step 7 output for run"));
            Assert.That(row.AttemptCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task FailStep08Async_EmptyError_ThrowsArgumentException()
    {
        // Arrange
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => sut.FailStep08Async(new Isin(FundIsin), string.Empty));
    }

    // ── ListOrphanedStep08Async ───────────────────────────────────────

    [Test]
    public async Task ListOrphanedStep08Async_MixedRows_ReturnsOnlyStep8RunsStartedBeforeSession()
    {
        // Arrange
        await SeedRowAsync("LU0000000081", IsinProgressState.Processing, step: 8, startedAt: SessionStart.AddHours(-1));
        await SeedRowAsync("LU0000000082", IsinProgressState.Processing, step: 7, startedAt: SessionStart.AddHours(-1));
        await SeedRowAsync("LU0000000083", IsinProgressState.Processing, step: 8, startedAt: SessionStart.AddMinutes(5));
        await SeedRowAsync("LU0000000084", IsinProgressState.Free, step: 8, startedAt: null);
        await SeedRowAsync("LU0000000085", IsinProgressState.Processing, step: 8, startedAt: null);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var orphaned = await sut.ListOrphanedStep08Async(SessionStart);

        // Assert
        Assert.That(orphaned.Select(r => r.Isin), Is.EquivalentTo(new[] { "LU0000000081", "LU0000000085" }));
    }

    // ── ReadStep08RecordsAsync ────────────────────────────────────────

    [Test]
    public async Task ReadStep08RecordsAsync_RowsWithRecords_ReturnsThemInUniverseOrder()
    {
        // Arrange
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        await SeedFinishedRowAsync("LU0000000092", MakeRecord("LU0000000092"));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var records = await sut.ReadStep08RecordsAsync(
            [new Isin("LU0000000092"), new Isin("LU0000000091")]);

        // Assert
        Assert.That(records.Select(r => r.Isin.Value), Is.EqualTo(new[] { "LU0000000092", "LU0000000091" }));
    }

    [Test]
    public async Task ReadStep08RecordsAsync_FundWithoutRecord_SkipsIt()
    {
        // Arrange — a fund that failed before step 8: step 1's claim cleared the column.
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        await SeedFinishedRowAsync("LU0000000092", record: null);
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var records = await sut.ReadStep08RecordsAsync(
            [new Isin("LU0000000091"), new Isin("LU0000000092")]);

        // Assert
        Assert.That(records.Select(r => r.Isin.Value), Is.EqualTo(new[] { "LU0000000091" }));
    }

    [Test]
    public async Task ReadStep08RecordsAsync_FundWithoutRow_SkipsIt()
    {
        // Arrange
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var records = await sut.ReadStep08RecordsAsync(
            [new Isin("LU0000000091"), new Isin("LU0000000093")]);

        // Assert
        Assert.That(records.Select(r => r.Isin.Value), Is.EqualTo(new[] { "LU0000000091" }));
    }

    [Test]
    public async Task ReadStep08RecordsAsync_RowOutsideUniverse_LeavesItOut()
    {
        // Arrange — a row from a fund the company filter no longer matches.
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        await SeedFinishedRowAsync("LU0000000094", MakeRecord("LU0000000094"));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var records = await sut.ReadStep08RecordsAsync([new Isin("LU0000000091")]);

        // Assert
        Assert.That(records.Select(r => r.Isin.Value), Is.EqualTo(new[] { "LU0000000091" }));
    }

    [Test]
    public async Task ReadStep08RecordsAsync_EmptyUniverse_ReturnsEmpty()
    {
        // Arrange
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var records = await sut.ReadStep08RecordsAsync([]);

        // Assert
        Assert.That(records, Is.Empty);
    }

    // ── SaveStep09Async ───────────────────────────────────────────────

    [Test]
    public async Task SaveStep09Async_FinishedRow_WritesStep09JsonOnly()
    {
        // Arrange — a signal-driven pass must not lock the row or take it over: state, run
        // id, step marker and every other column stay as step 8 left them.
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        var before = await _repo.GetAsync(Partition, "LU0000000091");
        var enriched = MakeRecord("LU0000000091", rotationPairId: "rot_2026-W43_a");
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.SaveStep09Async([enriched]);

        // Assert
        var row = await _repo.GetAsync(Partition, "LU0000000091");
        Assert.Multiple(() =>
        {
            Assert.That(row!.Step09Json, Does.Contain("rot_2026-W43_a"));
            Assert.That(row.State, Is.EqualTo(IsinProgressState.Free));
            Assert.That(row.RunId, Is.EqualTo(before!.RunId));
            Assert.That(row.CurrentStep, Is.EqualTo(8));
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date2));
            Assert.That(row.Step08Json, Is.EqualTo(before.Step08Json));
        });
    }

    [Test]
    public async Task SaveStep09Async_SecondPass_OverwritesTheFirst()
    {
        // Arrange — two triggers can both run the pass; the later one wins.
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.SaveStep09Async([MakeRecord("LU0000000091", rotationPairId: "rot_2026-W43_a")]);

        // Act
        await sut.SaveStep09Async([MakeRecord("LU0000000091", rotationPairId: "rot_2026-W43_b")]);

        // Assert
        var row = await _repo.GetAsync(Partition, "LU0000000091");
        Assert.That(row!.Step09Json, Does.Contain("rot_2026-W43_b").And.Not.Contain("rot_2026-W43_a"));
    }

    [Test]
    public async Task SaveStep09Async_FundWithoutRow_SkipsItAndReturnsTheRowsWritten()
    {
        // Arrange
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var written = await sut.SaveStep09Async(
            [MakeRecord("LU0000000091"), MakeRecord("LU0000000095")]);

        // Assert
        var missing = await _repo.GetAsync(Partition, "LU0000000095");
        Assert.Multiple(() =>
        {
            Assert.That(written.Select(r => r.Isin), Is.EqualTo(new[] { "LU0000000091" }));
            Assert.That(missing, Is.Null);
        });
    }

    [Test]
    public async Task SaveStep09Async_Written_ReadsBackThroughReadStepOutput()
    {
        // Arrange — the run id is left alone, so the row's own run id finds the record.
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.SaveStep09Async([MakeRecord("LU0000000091", rotationPairId: "rot_2026-W43_a")]);

        // Act
        var output = await sut.ReadStepOutputAsync(StepId.UniverseEnricher, new PipelineRunId("run-LU0000000091"));

        // Assert
        Assert.That(output!.Funds.Single().RotationPairId, Is.EqualTo("rot_2026-W43_a"));
    }

    // ── ReadStep09OutputAsync ─────────────────────────────────────────

    [Test]
    public async Task ReadStep09OutputAsync_SavedPass_ReturnsItsRecordsInUniverseOrder()
    {
        // Arrange — each row keeps its own run id, so no single run id gathers the pass.
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        await SeedFinishedRowAsync("LU0000000092", MakeRecord("LU0000000092"));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.SaveStep09Async([
            MakeRecord("LU0000000091", rotationPairId: "rot_2026-W43_a"),
            MakeRecord("LU0000000092", rotationPairId: "rot_2026-W43_a"),
        ]);

        // Act
        var output = await sut.ReadStep09OutputAsync([new Isin("LU0000000092"), new Isin("LU0000000091")]);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(output!.Funds.Select(f => f.Isin.Value), Is.EqualTo(new[] { "LU0000000092", "LU0000000091" }));
            Assert.That(output.Json, Does.Contain("rot_2026-W43_a"));
        });
    }

    [Test]
    public async Task ReadStep09OutputAsync_FundWithoutStep9Record_SkipsIt()
    {
        // Arrange — a fund step 1 claimed since the pass: its columns were cleared.
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        await SeedFinishedRowAsync("LU0000000092", MakeRecord("LU0000000092"));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.SaveStep09Async([MakeRecord("LU0000000091")]);

        // Act
        var output = await sut.ReadStep09OutputAsync([new Isin("LU0000000091"), new Isin("LU0000000092")]);

        // Assert
        Assert.That(output!.Funds.Select(f => f.Isin.Value), Is.EqualTo(new[] { "LU0000000091" }));
    }

    [Test]
    public async Task ReadStep09OutputAsync_NoPassYet_ReturnsNull()
    {
        // Arrange
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var output = await sut.ReadStep09OutputAsync([new Isin("LU0000000091")]);

        // Assert
        Assert.That(output, Is.Null);
    }

    // ── SaveStep10Async ───────────────────────────────────────────────

    [Test]
    public async Task SaveStep10Async_FinishedRow_WritesStep10JsonOnly()
    {
        // Arrange — step 10 runs outside the fund's run, as step 9 does: nothing else moves.
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        var before = await _repo.GetAsync(Partition, "LU0000000091");
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.SaveStep10Async(Step10RunA, MakeTrades(GeneratedA, Buy("LU0000000091", 10_000m)));

        // Assert
        var row = await _repo.GetAsync(Partition, "LU0000000091");
        Assert.Multiple(() =>
        {
            Assert.That(row!.Step10Json, Does.Contain(Step10RunA.Value));
            Assert.That(row.State, Is.EqualTo(IsinProgressState.Free));
            Assert.That(row.RunId, Is.EqualTo(before!.RunId));
            Assert.That(row.CurrentStep, Is.EqualTo(8));
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(Date2));
            Assert.That(row.Step08Json, Is.EqualTo(before.Step08Json));
            Assert.That(row.Step09Json, Is.EqualTo(before.Step09Json));
        });
    }

    [Test]
    public async Task SaveStep10Async_FundWithoutRow_SkipsItAndReturnsTheRowsWritten()
    {
        // Arrange
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var written = await sut.SaveStep10Async(Step10RunA,
            MakeTrades(GeneratedA, Buy("LU0000000091", 10_000m), Buy("LU0000000095", 5_000m)));

        // Assert
        var missing = await _repo.GetAsync(Partition, "LU0000000095");
        Assert.Multiple(() =>
        {
            Assert.That(written.Select(r => r.Isin), Is.EqualTo(new[] { "LU0000000091" }));
            Assert.That(missing, Is.Null);
        });
    }

    [Test]
    public async Task SaveStep10Async_Written_ReadsBackAsTheWholeOutput()
    {
        // Arrange — a trade, a fund with both a Hold and a rejection (core-locked), a fund-level
        // violation and one naming no fund: every part must come back, the portfolio half once.
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        await SeedFinishedRowAsync("LU0000000092", MakeRecord("LU0000000092"));
        var output = new TradesOutput
        {
            GeneratedAt = GeneratedA,
            IsoWeek = "2026-W46",
            ConfigVersion = "1.0.0",
            Trades = [Buy("LU0000000091", 10_000m), Trade("LU0000000092", TradeType.Hold, 0m)],
            RejectedRecommendations =
            [
                new RejectedRecommendation
                {
                    Isin = "LU0000000092", SourceRecommendation = Recommendation.ThesisExit,
                    RejectedBecause = "core_locked", WouldHaveBeen = "Sell 30000 kr",
                },
            ],
            CapitalSummary = MakeSummary(cashRemaining: 40_000m),
            ConstraintViolations =
            [
                new ConstraintViolation { ViolationType = "cash_floor_unmet", Message = "portfolio-wide" },
                new ConstraintViolation
                {
                    ViolationType = "core_locked_recommendation_suppressed", Isin = "LU0000000092", Message = "fund",
                },
            ],
        };
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.SaveStep10Async(Step10RunA, output);

        // Act
        var read = await sut.ReadStep10OutputAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(read!.GeneratedAt, Is.EqualTo(output.GeneratedAt));
            Assert.That(read.IsoWeek, Is.EqualTo(output.IsoWeek));
            Assert.That(read.ConfigVersion, Is.EqualTo(output.ConfigVersion));
            Assert.That(Json(read.Trades), Is.EqualTo(Json(output.Trades)));
            Assert.That(Json(read.RejectedRecommendations), Is.EqualTo(Json(output.RejectedRecommendations)));
            Assert.That(Json(read.CapitalSummary), Is.EqualTo(Json(output.CapitalSummary)));
            Assert.That(Json(read.ConstraintViolations), Is.EqualTo(Json(output.ConstraintViolations)));
        });
    }

    // ── ReadStep10OutputAsync ─────────────────────────────────────────

    [Test]
    public async Task ReadStep10OutputAsync_LaterRunReachingFewerFunds_ReturnsTheLaterRunOnly()
    {
        // Arrange — the later run names one fund; the other keeps the earlier run's slice.
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        await SeedFinishedRowAsync("LU0000000092", MakeRecord("LU0000000092"));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.SaveStep10Async(Step10RunA,
            MakeTrades(GeneratedA, Buy("LU0000000091", 10_000m), Buy("LU0000000092", 10_000m)));
        await sut.SaveStep10Async(Step10RunB,
            MakeTrades(GeneratedB, Buy("LU0000000091", 7_000m)));

        // Act
        var read = await sut.ReadStep10OutputAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(read!.GeneratedAt, Is.EqualTo(GeneratedB));
            Assert.That(read.Trades.Select(t => (t.Isin.Value, t.AmountKr)),
                Is.EqualTo(new[] { ("LU0000000091", 7_000m) }));
        });
    }

    [Test]
    public async Task ReadStep10OutputAsync_NothingStored_ReturnsNull()
    {
        // Arrange
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        var read = await sut.ReadStep10OutputAsync();

        // Assert
        Assert.That(read, Is.Null);
    }

    // ── Step10Json survives the other writers ─────────────────────────

    [Test]
    public async Task StartStep01Async_RowWithStep10Slice_KeepsIt()
    {
        // Arrange — the claim clears the fund run's columns, not the day's portfolio run.
        await SeedFinishedRowAsync(FundIsin, MakeRecord(FundIsin));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.SaveStep10Async(Step10RunA, MakeTrades(GeneratedA, Buy(FundIsin, 10_000m)));
        var before = await _repo.GetAsync(Partition, FundIsin);

        // Act
        await sut.StartStep01Async(new Isin(FundIsin), Date2.AddDays(1), TestCompany);

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.Step08Json, Is.Null);
            Assert.That(row.Step10Json, Is.EqualTo(before!.Step10Json).And.Not.Null);
        });
    }

    [Test]
    public async Task CompleteStep08Async_RowWithStep10Slice_KeepsIt()
    {
        // Arrange
        await _repo.UpsertAsync(new IsinProgressEntity
        {
            PartitionKey = Partition,
            RowKey = FundIsin,
            Isin = FundIsin,
            State = IsinProgressState.Processing,
            RunId = RunId,
            NavDate = Date2,
            CurrentStep = 8,
            ProcessingStartedAt = StartedAt,
            Step10Json = "slice",
        });
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();

        // Act
        await sut.CompleteStep08Async(new Isin(FundIsin));

        // Assert
        var row = await _repo.GetAsync(Partition, FundIsin);
        Assert.That(row!.Step10Json, Is.EqualTo("slice"));
    }

    [Test]
    public async Task SaveStep09Async_RowWithStep10Slice_KeepsIt()
    {
        // Arrange
        await SeedFinishedRowAsync("LU0000000091", MakeRecord("LU0000000091"));
        var sut = _fixture.Create<RepositoryBackedIsinProgressStore>();
        await sut.SaveStep10Async(Step10RunA, MakeTrades(GeneratedA, Buy("LU0000000091", 10_000m)));
        var before = await _repo.GetAsync(Partition, "LU0000000091");

        // Act
        await sut.SaveStep09Async([MakeRecord("LU0000000091", rotationPairId: "rot_2026-W46_a")]);

        // Assert
        var row = await _repo.GetAsync(Partition, "LU0000000091");
        Assert.That(row!.Step10Json, Is.EqualTo(before!.Step10Json).And.Not.Null);
    }

    private static readonly PipelineRunId Step10RunA = new("universe-20261114-2300");
    private static readonly PipelineRunId Step10RunB = new("universe-20261114-2310");
    private const string GeneratedA = "2026-11-14T22:00:00.0000000+00:00";
    private const string GeneratedB = "2026-11-14T22:10:00.0000000+00:00";

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, JsonOptions.Default);

    private static Trade Buy(string isin, decimal amount) => Trade(isin, TradeType.Buy, amount);

    private static Trade Trade(string isin, TradeType type, decimal amount) => new()
    {
        Isin = isin,
        FundName = $"Test Fund {isin}",
        TradeType = type,
        TradeReason = "synthetic",
        AmountKr = amount,
        SourceRecommendation = Recommendation.CatalystEntry,
        SourceConviction = 0.7m,
        AuditNotes = [],
    };

    private static CapitalSummary MakeSummary(decimal cashRemaining) => new()
    {
        PortfolioValueKr = 100_000m,
        CashAvailableKr = 50_000m,
        CashRemainingKr = cashRemaining,
        CashFloorKr = 5_000m,
        CashPolicy = new CashPolicySummary { FloorPct = 0.05m },
    };

    private static TradesOutput MakeTrades(string generatedAt, params Trade[] trades) => new()
    {
        GeneratedAt = generatedAt,
        IsoWeek = "2026-W46",
        ConfigVersion = "1.0.0",
        Trades = trades,
        RejectedRecommendations = [],
        CapitalSummary = MakeSummary(cashRemaining: 40_000m),
        ConstraintViolations = [],
    };

    private Task SeedFinishedRowAsync(string isin, FundRecord? record)
        => _repo.UpsertAsync(new IsinProgressEntity
        {
            PartitionKey = Partition,
            RowKey = isin,
            Isin = isin,
            Company = TestCompany,
            State = IsinProgressState.Free,
            RunId = new PipelineRunId($"run-{isin}"),
            NavDate = Date2,
            CurrentStep = 8,
            LatestProcessedNavDate = Date2,
            Step08Json = record is null ? null : JsonSerializer.Serialize(record, JsonOptions.Default),
        });

    private static FundRecord MakeRecord(string isin, string? rotationPairId = null) => new()
    {
        Isin = isin,
        Metadata = new FundMetadata
        {
            Isin = isin,
            Name = $"Test Fund {isin}",
            CompanyName = "TestCo",
            CurrencyCode = "SEK",
            Category = "Branschfond, Energi",
            FundType = "EQUITY_FUND",
            ManagedType = "ACTIVE",
            TotalFee = 1.0m,
            RecommendedHoldingPeriod = "FIVE_YEAR",
        },
        NavBuckets = Array.Empty<NavBucket>(),
        RotationPairId = rotationPairId,
    };

    private Task SeedRowAsync(string isin, IsinProgressState state, int step, DateTimeOffset? startedAt)
        => _repo.UpsertAsync(new IsinProgressEntity
        {
            PartitionKey = Partition,
            RowKey = isin,
            Isin = isin,
            State = state,
            RunId = new PipelineRunId($"run-{isin}"),
            NavDate = Date2,
            CurrentStep = step,
            ProcessingStartedAt = startedAt,
        });

    private Task SeedInFlightAsync(
        DateTimeOffset? navDate, DateTimeOffset? anchor, string? lastError = null, int attemptCount = 0)
        => _repo.UpsertAsync(new IsinProgressEntity
        {
            PartitionKey = Partition,
            RowKey = FundIsin,
            Isin = FundIsin,
            Company = TestCompany,
            State = IsinProgressState.Processing,
            RunId = RunId,
            NavDate = navDate,
            CurrentStep = 1,
            LatestProcessedNavDate = anchor,
            ProcessingStartedAt = StartedAt,
            LastError = lastError,
            AttemptCount = attemptCount,
            Step01Json = "step1",
        });
}
