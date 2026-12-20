using AutoFixture;
using AutoFixture.AutoMoq;
using Azure;
using Azure.Core;
using Azure.Data.Tables;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Storage.Bank;
using FikaFinans.Application.Storage.Bank.Entities;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Pipeline;
using FikaFinans.Infrastructure.Storage.AzureDataTables;

namespace FikaFinans.Infrastructure.Tests.Storage.AzureDataTables;

/// <summary>
/// Runs against Azurite (local Azure Storage emulator). Each test gets its own throwaway
/// table; with Azurite not running every test is ignored, not failed.
/// </summary>
[TestFixture]
[TestOf(typeof(AzureDataTablesIsinProgressRepository))]
public sealed class AzureDataTablesIsinProgressRepositoryTests
{
    // Azurite's well-known development account — public, not a secret.
    private const string Azurite = "UseDevelopmentStorage=true";
    private const string Partition = "isin-progress";
    private const string FundIsin = "LU0000000001";

    private IFixture _fixture = null!;
    private TableClient _table = null!;
    private AzureDataTablesIsinProgressRepository _sut = null!;

    [SetUp]
    public async Task SetUp()
    {
        // No retries: an absent emulator should be reported at once, not after backoff.
        var options = new TableClientOptions { Retry = { MaxRetries = 0, NetworkTimeout = TimeSpan.FromSeconds(3) } };
        _table = new TableClient(Azurite, $"t{Guid.NewGuid():N}", options);

        try
        {
            await _table.CreateIfNotExistsAsync();
        }
        catch (Exception ex) when (ex is RequestFailedException or AggregateException or HttpRequestException)
        {
            Assert.Ignore($"Azurite not reachable on 127.0.0.1:10002 — {ex.GetType().Name}");
        }

        _fixture = new Fixture().Customize(new AutoMoqCustomization());
        _fixture.Inject(_table);
        _sut = _fixture.Create<AzureDataTablesIsinProgressRepository>();
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_sut is not null)
            await _table.DeleteAsync();
    }

    [Test]
    public async Task GetAsync_MissingRow_ReturnsNull()
    {
        // Act
        var result = await _sut.GetAsync(Partition, FundIsin);

        // Assert
        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task UpsertAsync_NewRow_PersistsAllColumns()
    {
        // Arrange
        var entity = new IsinProgressEntity
        {
            PartitionKey = Partition,
            RowKey = FundIsin,
            Isin = FundIsin,
            Company = Company.From("Länsförsäkringar"),
            State = IsinProgressState.Processing,
            RunId = PipelineRunId.From("run-1"),
            NavDate = new DateTimeOffset(2026, 6, 5, 0, 0, 0, TimeSpan.Zero),
            CurrentStep = 4,
            LatestProcessedNavDate = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero),
            ProcessingStartedAt = new DateTimeOffset(2026, 6, 5, 12, 0, 0, TimeSpan.Zero),
            LastError = "none",
            AttemptCount = 1,
            Step01Json = "{\"step\":1}",
            Step04Json = "{\"step\":4}",
            Step10Json = "{\"step\":10}",
        };

        // Act
        await _sut.UpsertAsync(entity);
        var row = await _sut.GetAsync(Partition, FundIsin);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(row, Is.Not.Null);
            Assert.That(row!.PartitionKey, Is.EqualTo(Partition));
            Assert.That(row.RowKey, Is.EqualTo(FundIsin));
            Assert.That(row.Isin, Is.EqualTo(FundIsin));
            Assert.That(row.Company, Is.EqualTo(Company.From("Länsförsäkringar")));
            Assert.That(row.State, Is.EqualTo(IsinProgressState.Processing));
            Assert.That(row.RunId, Is.EqualTo(PipelineRunId.From("run-1")));
            Assert.That(row.NavDate, Is.EqualTo(entity.NavDate));
            Assert.That(row.CurrentStep, Is.EqualTo(4));
            Assert.That(row.LatestProcessedNavDate, Is.EqualTo(entity.LatestProcessedNavDate));
            Assert.That(row.ProcessingStartedAt, Is.EqualTo(entity.ProcessingStartedAt));
            Assert.That(row.LastError, Is.EqualTo("none"));
            Assert.That(row.AttemptCount, Is.EqualTo(1));
            Assert.That(row.Step01Json, Is.EqualTo("{\"step\":1}"));
            Assert.That(row.Step02Json, Is.Null);
            Assert.That(row.Step04Json, Is.EqualTo("{\"step\":4}"));
            Assert.That(row.Step10Json, Is.EqualTo("{\"step\":10}"));
        });
    }

    [Test]
    public async Task UpsertAsync_ExistingRow_ReplacesEveryColumn()
    {
        // Arrange — the second write leaves Step02Json and the run unset; a merge would keep them.
        await _sut.UpsertAsync(new IsinProgressEntity
        {
            PartitionKey = Partition, RowKey = FundIsin, Isin = FundIsin,
            State = IsinProgressState.Processing, RunId = PipelineRunId.From("run-1"),
            CurrentStep = 2, Step02Json = "old",
        });

        // Act
        await _sut.UpsertAsync(new IsinProgressEntity
        {
            PartitionKey = Partition, RowKey = FundIsin, Isin = FundIsin,
            State = IsinProgressState.Free, CurrentStep = 9, Step09Json = "new",
        });
        var row = await _sut.GetAsync(Partition, FundIsin);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(row!.State, Is.EqualTo(IsinProgressState.Free));
            Assert.That(row.CurrentStep, Is.EqualTo(9));
            Assert.That(row.RunId, Is.Null);
            Assert.That(row.Step02Json, Is.Null);
            Assert.That(row.Step09Json, Is.EqualTo("new"));
        });
    }

    [Test]
    public async Task UpsertAsync_NoCompany_ReadsBackDefaultCompany()
    {
        // Arrange — a row written before its company was known.
        await _sut.UpsertAsync(new IsinProgressEntity
        {
            PartitionKey = Partition, RowKey = FundIsin, Isin = FundIsin, State = IsinProgressState.Free,
        });

        // Act
        var row = await _sut.GetAsync(Partition, FundIsin);

        // Assert
        Assert.That(row!.Company, Is.EqualTo(default(Company)));
    }

    [Test]
    public async Task QueryPartitionAsync_RowsInSeveralPartitions_ReturnsOnlyThatPartitionsRows()
    {
        // Arrange
        await _sut.UpsertAsync(Row("LU0000000001"));
        await _sut.UpsertAsync(Row("LU0000000002"));
        await _sut.UpsertAsync(Row("LU0000000003", partition: "other"));

        // Act
        var rows = await _sut.QueryPartitionAsync(Partition);

        // Assert
        Assert.That(rows.Select(r => r.Isin), Is.EquivalentTo(new[] { "LU0000000001", "LU0000000002" }));
    }

    [Test]
    public async Task QueryPartitionAsync_EmptyPartition_ReturnsEmptyList()
    {
        // Act
        var rows = await _sut.QueryPartitionAsync(Partition);

        // Assert
        Assert.That(rows, Is.Empty);
    }

    [Test]
    public async Task QueryPartitionStatusAsync_Step2_CarriesStep02JsonOnly()
    {
        // Arrange — every neighbouring output column filled, so the wrong one would show.
        await _sut.UpsertAsync(Row(FundIsin, step01: "step1", step02: "step2", step03: "step3"));

        // Act
        var rows = await _sut.QueryPartitionStatusAsync(Partition, StepId.MetricsCalculator);

        // Assert
        Assert.That(rows.Single().OutputJson, Is.EqualTo("step2"));
    }

    [Test]
    public async Task QueryPartitionStatusAsync_Step10_CarriesStep10Json()
    {
        // Arrange — the two-digit column name, at the top of the range.
        await _sut.UpsertAsync(Row(FundIsin, step01: "step1", step10: "step10"));

        // Act
        var rows = await _sut.QueryPartitionStatusAsync(Partition, StepId.PortfolioConstructor);

        // Assert
        Assert.That(rows.Single().OutputJson, Is.EqualTo("step10"));
    }

    [Test]
    public async Task QueryPartitionStatusAsync_StepNotStored_OutputJsonIsNull()
    {
        // Arrange
        await _sut.UpsertAsync(Row(FundIsin, step01: "step1"));

        // Act
        var rows = await _sut.QueryPartitionStatusAsync(Partition, StepId.MetricsCalculator);

        // Assert
        Assert.That(rows.Single().OutputJson, Is.Null);
    }

    [Test]
    public async Task QueryPartitionStatusAsync_Row_CarriesTheStatusColumns()
    {
        // Arrange
        var started = new DateTimeOffset(2026, 6, 5, 12, 0, 0, TimeSpan.Zero);
        await _sut.UpsertAsync(new IsinProgressEntity
        {
            PartitionKey = Partition, RowKey = FundIsin, Isin = FundIsin,
            State = IsinProgressState.Processing, RunId = PipelineRunId.From("run-1"),
            CurrentStep = 2, ProcessingStartedAt = started, LastError = "boom", AttemptCount = 3,
        });

        // Act
        var row = (await _sut.QueryPartitionStatusAsync(Partition, StepId.MetricsCalculator)).Single();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(row.Isin, Is.EqualTo(FundIsin));
            Assert.That(row.State, Is.EqualTo(IsinProgressState.Processing));
            Assert.That(row.RunId, Is.EqualTo(PipelineRunId.From("run-1")));
            Assert.That(row.CurrentStep, Is.EqualTo(2));
            Assert.That(row.ProcessingStartedAt, Is.EqualTo(started));
            Assert.That(row.LastError, Is.EqualTo("boom"));
            Assert.That(row.AttemptCount, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task QueryPartitionStatusAsync_DefaultStepId_Throws()
    {
        // default(StepId) is the one way to hold a step with no column.
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => _sut.QueryPartitionStatusAsync(Partition, default));
    }

    [Test]
    public async Task DeleteAsync_RemovesTargetRow()
    {
        // Arrange
        await _sut.UpsertAsync(Row("LU0000000001"));
        await _sut.UpsertAsync(Row("LU0000000002"));

        // Act
        await _sut.DeleteAsync(Partition, "LU0000000001");

        // Assert
        var rows = await _sut.QueryPartitionAsync(Partition);
        Assert.That(rows.Select(r => r.Isin), Is.EqualTo(new[] { "LU0000000002" }));
    }

    [Test]
    public async Task DeleteAsync_MissingRow_DoesNotThrow()
    {
        await Assert.DoesNotThrowAsync(() => _sut.DeleteAsync(Partition, FundIsin));
    }

    [Test]
    public async Task UpsertBatchAsync_AllRowsLandInTargetPartition()
    {
        // Act
        await _sut.UpsertBatchAsync(Partition, [Row("LU0000000001"), Row("LU0000000002")]);

        // Assert
        var rows = await _sut.QueryPartitionAsync(Partition);
        Assert.That(rows.Select(r => r.RowKey), Is.EquivalentTo(new[] { "LU0000000001", "LU0000000002" }));
    }

    [Test]
    public async Task UpsertBatchAsync_ExistingRow_ReplacesEveryColumn()
    {
        // Arrange
        await _sut.UpsertAsync(Row(FundIsin, step01: "old", step02: "old"));

        // Act
        await _sut.UpsertBatchAsync(Partition, [Row(FundIsin, step01: "new")]);

        // Assert
        var row = await _sut.GetAsync(Partition, FundIsin);
        Assert.Multiple(() =>
        {
            Assert.That(row!.Step01Json, Is.EqualTo("new"));
            Assert.That(row.Step02Json, Is.Null);
        });
    }

    [Test]
    public async Task UpsertBatchAsync_CrossPartitionRow_ThrowsAndWritesNothing()
    {
        // Arrange
        IsinProgressEntity[] mixed = [Row("LU0000000001"), Row("LU0000000002", partition: "wrong")];

        // Act
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.UpsertBatchAsync(Partition, mixed));

        // Assert
        var rows = await _sut.QueryPartitionAsync(Partition);
        Assert.Multiple(() =>
        {
            Assert.That(thrown, Is.Not.Null);
            Assert.That(rows, Is.Empty);
        });
    }

    [Test]
    public async Task UpsertBatchAsync_MoreThan100Rows_Throws()
    {
        // Arrange — one over Azure's transaction limit; the store chunks before calling.
        var rows = Enumerable.Range(1, 101).Select(i => Row($"LU{i:0000000000}")).ToList();

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.UpsertBatchAsync(Partition, rows));
    }

    [Test]
    public async Task UpsertBatchAsync_EmptyBatch_WritesNothing()
    {
        // Act
        await _sut.UpsertBatchAsync(Partition, []);

        // Assert
        Assert.That(await _sut.QueryPartitionAsync(Partition), Is.Empty);
    }

    private static IsinProgressEntity Row(
        string isin,
        string partition = Partition,
        string? step01 = null,
        string? step02 = null,
        string? step03 = null,
        string? step10 = null) => new()
    {
        PartitionKey = partition,
        RowKey = isin,
        Isin = isin,
        State = IsinProgressState.Free,
        Step01Json = step01,
        Step02Json = step02,
        Step03Json = step03,
        Step10Json = step10,
    };
}
