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
    public async Task QueryPartitionAsync_Stub_ReturnsEmpty()
    {
        // Act
        var rows = await _sut.QueryPartitionAsync(Partition);

        // Assert
        Assert.That(rows, Is.Empty);
    }

    [Test]
    public async Task QueryPartitionStatusAsync_Stub_ReturnsEmpty()
    {
        // Act
        var rows = await _sut.QueryPartitionStatusAsync(Partition, StepId.DataLoader);

        // Assert
        Assert.That(rows, Is.Empty);
    }

    [Test]
    public async Task UpsertBatchAsync_Stub_ThrowsNotSupported()
    {
        // Arrange
        var entities = new[] { new IsinProgressEntity { PartitionKey = Partition, RowKey = FundIsin, Isin = FundIsin } };

        // Act & Assert
        await Assert.ThrowsAsync<NotSupportedException>(() => _sut.UpsertBatchAsync(Partition, entities));
    }

    [Test]
    public async Task DeleteAsync_Stub_ThrowsNotSupported()
    {
        // Act & Assert
        await Assert.ThrowsAsync<NotSupportedException>(() => _sut.DeleteAsync(Partition, FundIsin));
    }
}
