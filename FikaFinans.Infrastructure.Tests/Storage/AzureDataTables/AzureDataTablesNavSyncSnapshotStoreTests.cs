using AutoFixture;
using AutoFixture.AutoMoq;
using Azure;
using Azure.Data.Tables;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Infrastructure.Storage.AzureDataTables;

using AzureRow = Azure.Data.Tables.TableEntity;

namespace FikaFinans.Infrastructure.Tests.Storage.AzureDataTables;

/// <summary>
/// Runs against Azurite (local Azure Storage emulator). Each test gets its own throwaway
/// table; with Azurite not running every test is ignored, not failed.
/// </summary>
[TestFixture]
[TestOf(typeof(AzureDataTablesNavSyncSnapshotStore))]
public sealed class AzureDataTablesNavSyncSnapshotStoreTests
{
    // Azurite's well-known development account — public, not a secret.
    private const string Azurite = "UseDevelopmentStorage=true";
    private const string Partition = "nav-sync-snapshot";

    private static readonly DateTimeOffset June5 = new(2026, 6, 5, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset June4 = new(2026, 6, 4, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset CheckedAt = new(2026, 6, 5, 6, 30, 0, TimeSpan.Zero);

    private IFixture _fixture = null!;
    private TableClient _table = null!;
    private AzureDataTablesNavSyncSnapshotStore _sut = null!;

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
        _sut = _fixture.Create<AzureDataTablesNavSyncSnapshotStore>();
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_sut is not null)
            await _table.DeleteAsync();
    }

    private Task AddRowAsync(string isin, DateTimeOffset navDate, string company, string name) =>
        _table.AddEntityAsync(new AzureRow(Partition, isin)
        {
            ["Name"] = name,
            ["CompanyName"] = company,
            ["NavDate"] = navDate,
            ["CheckedAt"] = CheckedAt,
        });

    [Test]
    public void TableName_IsTheDocumentedName()
    {
        // Assert
        Assert.That(AzureDataTablesNavSyncSnapshotStore.TableName, Is.EqualTo("NavSyncSnapshot"));
    }

    [Test]
    public async Task GetAsync_NoCheckYet_ReturnsEmpty()
    {
        // Act
        var result = await _sut.GetAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.CheckedAt, Is.Null);
            Assert.That(result.Funds, Is.Empty);
        });
    }

    [Test]
    public async Task GetAsync_SavedRows_ReturnsFundsAndCheckTime()
    {
        // Arrange
        await AddRowAsync("LU0000000001", June5, "Schroder", "Fund One");
        await AddRowAsync("LU0000000002", June4, "Länsförsäkringar", "Fund Two");

        // Act
        var result = await _sut.GetAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.CheckedAt, Is.EqualTo(CheckedAt));
            Assert.That(result.Funds, Is.EquivalentTo(new[]
            {
                new FundNavInfo("LU0000000001", June5, "Schroder", "Fund One"),
                new FundNavInfo("LU0000000002", June4, "Länsförsäkringar", "Fund Two"),
            }));
        });
    }

    [Test]
    public async Task GetAsync_RowInAnotherPartition_IsIgnored()
    {
        // Arrange
        await AddRowAsync("LU0000000001", June5, "Schroder", "Fund One");
        await _table.AddEntityAsync(new AzureRow("something-else", "LU0000000002") { ["NavDate"] = June5 });

        // Act
        var result = await _sut.GetAsync();

        // Assert
        Assert.That(result.Funds.Select(f => f.Isin.Value), Is.EqualTo(new[] { "LU0000000001" }));
    }

    [Test]
    public async Task GetLatestNavDatesAsync_SavedRows_ReturnsTheSnapshotsFunds()
    {
        // Arrange
        await AddRowAsync("LU0000000001", June5, "Schroder", "Fund One");

        // Act
        var result = await ((ILatestNavProvider)_sut).GetLatestNavDatesAsync();

        // Assert
        Assert.That(result, Is.EqualTo(new[] { new FundNavInfo("LU0000000001", June5, "Schroder", "Fund One") }));
    }

    [Test]
    public async Task SaveAsync_NewFunds_AreReadBackWithTheCheckTime()
    {
        // Arrange
        var funds = new[]
        {
            new FundNavInfo("LU0000000001", June5, "Schroder", "Fund One"),
            new FundNavInfo("LU0000000002", June4, "Länsförsäkringar", "Fund Two"),
        };

        // Act
        await _sut.SaveAsync(funds, CheckedAt);
        var result = await _sut.GetAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.CheckedAt, Is.EqualTo(CheckedAt));
            Assert.That(result.Funds, Is.EquivalentTo(funds));
        });
    }

    [Test]
    public async Task SaveAsync_FundAlreadySaved_ReplacesItsRow()
    {
        // Arrange
        var laterCheck = CheckedAt.AddDays(1);
        await AddRowAsync("LU0000000001", June4, "Schroder", "Old Name");

        // Act
        await _sut.SaveAsync([new FundNavInfo("LU0000000001", June5, "Schroder", "New Name")], laterCheck);
        var result = await _sut.GetAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.CheckedAt, Is.EqualTo(laterCheck));
            Assert.That(result.Funds, Is.EqualTo(new[] { new FundNavInfo("LU0000000001", June5, "Schroder", "New Name") }));
        });
    }

    [Test]
    public async Task SaveAsync_FundNoLongerListed_DeletesItsRow()
    {
        // Arrange
        await AddRowAsync("LU0000000001", June4, "Schroder", "Stays");
        await AddRowAsync("LU0000000002", June4, "Schroder", "Gone from YR");

        // Act
        await _sut.SaveAsync([new FundNavInfo("LU0000000001", June5, "Schroder", "Stays")], CheckedAt);
        var result = await _sut.GetAsync();

        // Assert
        Assert.That(result.Funds.Select(f => f.Isin.Value), Is.EqualTo(new[] { "LU0000000001" }));
    }

    [Test]
    public async Task SaveAsync_MoreFundsThanOneTransactionHolds_SavesThemAll()
    {
        // Arrange — 250 rows: three transactions of at most 100.
        var funds = Enumerable.Range(1, 250)
            .Select(i => new FundNavInfo($"LU{i:0000000000}", June5, "Schroder", $"Fund {i}"))
            .ToList();

        // Act
        await _sut.SaveAsync(funds, CheckedAt);
        var result = await _sut.GetAsync();

        // Assert
        Assert.That(result.Funds, Has.Count.EqualTo(250));
    }

    [Test]
    public async Task SaveAsync_ManyFundsNoLongerListed_DeletesThemAll()
    {
        // Arrange — 150 saved funds disappear: more deletes than one transaction holds.
        var old = Enumerable.Range(1, 150)
            .Select(i => new FundNavInfo($"LU{i:0000000000}", June4, "Schroder", $"Fund {i}"))
            .ToList();
        await _sut.SaveAsync(old, CheckedAt);

        // Act
        await _sut.SaveAsync([new FundNavInfo("SE0000000001", June5, "Schroder", "Only one")], CheckedAt);
        var result = await _sut.GetAsync();

        // Assert
        Assert.That(result.Funds.Select(f => f.Isin.Value), Is.EqualTo(new[] { "SE0000000001" }));
    }

    [Test]
    public async Task SaveAsync_NoFunds_EmptiesTheSnapshot()
    {
        // Arrange
        await AddRowAsync("LU0000000001", June4, "Schroder", "Fund One");

        // Act
        await _sut.SaveAsync([], CheckedAt);
        var result = await _sut.GetAsync();

        // Assert
        Assert.That(result, Is.EqualTo(NavSyncSnapshot.Empty));
    }

    [Test]
    public async Task SaveAsync_DuplicateIsin_ThrowsAndWritesNothing()
    {
        // Arrange
        await AddRowAsync("LU0000000001", June4, "Schroder", "Fund One");
        var funds = new[]
        {
            new FundNavInfo("LU0000000002", June5, "Schroder", "Twice"),
            new FundNavInfo("lu0000000002", June5, "Schroder", "Twice"),
        };

        // Act
        var act = () => _sut.SaveAsync(funds, CheckedAt);

        // Assert
        Assert.That(async () => await act(), Throws.ArgumentException);
        var result = await _sut.GetAsync();
        Assert.That(result.Funds.Select(f => f.Isin.Value), Is.EqualTo(new[] { "LU0000000001" }));
    }

    [Test]
    public async Task SaveAsync_RowInAnotherPartition_IsLeftAlone()
    {
        // Arrange
        await _table.AddEntityAsync(new AzureRow("something-else", "LU0000000009") { ["NavDate"] = June5 });

        // Act
        await _sut.SaveAsync([new FundNavInfo("LU0000000001", June5, "Schroder", "Fund One")], CheckedAt);

        // Assert
        var other = await _table.GetEntityIfExistsAsync<AzureRow>("something-else", "LU0000000009");
        Assert.That(other.HasValue, Is.True);
    }

    [Test]
    public async Task GetLatestNavDatesAsync_NoCheckYet_ReturnsEmpty()
    {
        // Act
        var result = await ((ILatestNavProvider)_sut).GetLatestNavDatesAsync();

        // Assert
        Assert.That(result, Is.Empty);
    }
}
