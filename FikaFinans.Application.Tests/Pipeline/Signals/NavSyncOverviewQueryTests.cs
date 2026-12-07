using AutoFixture;
using AutoFixture.AutoMoq;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Domain.Identifiers;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace FikaFinans.Application.Tests.Pipeline.Signals;

[TestFixture]
[TestOf(typeof(NavSyncOverviewQuery))]
public sealed class NavSyncOverviewQueryTests
{
    private static readonly DateTimeOffset Nov20 = new(2026, 11, 20, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Nov27 = new(2026, 11, 27, 0, 0, 0, TimeSpan.Zero);

    private IFixture _fixture = null!;
    private Mock<INavChangeDetector> _detector = null!;
    private Mock<INavCheckTime> _checkTime = null!;
    private FakeTimeProvider _clock = null!;

    [SetUp]
    public void SetUp()
    {
        _fixture = new Fixture().Customize(new AutoMoqCustomization());
        _detector = _fixture.Freeze<Mock<INavChangeDetector>>();
        _checkTime = _fixture.Freeze<Mock<INavCheckTime>>();
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 8, 4, 0, TimeSpan.Zero));
        _fixture.Inject<TimeProvider>(_clock);
        _fixture.Inject(new NavSyncOptions { CompanyFilter = "Schroder" });

        SetupRows();
    }

    private NavSyncOverviewQuery CreateSut() => _fixture.Create<NavSyncOverviewQuery>();

    private void SetupRows(params NavSyncStatusRow[] rows) =>
        _detector
            .Setup(x => x.DescribeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);

    private static NavSyncStatusRow Row(string isin, NavSyncStatusKind kind, DateTimeOffset? lastProcessed = null) =>
        new(new Isin(isin), $"Fund {isin}", "Schroder", Nov27, lastProcessed, kind);

    [TestCase(NavSyncStatusKind.New, NavSyncFundGroup.WillRaise)]
    [TestCase(NavSyncStatusKind.Changed, NavSyncFundGroup.WillRaise)]
    [TestCase(NavSyncStatusKind.Processing, NavSyncFundGroup.InRun)]
    [TestCase(NavSyncStatusKind.UpToDate, NavSyncFundGroup.UpToDate)]
    public async Task GetAsync_StatusKind_LandsInItsGroup(NavSyncStatusKind kind, NavSyncFundGroup expected)
    {
        // Arrange
        SetupRows(Row("LU0240877869", kind));

        // Act
        var overview = await CreateSut().GetAsync();

        // Assert
        Assert.That(overview.Funds.Single().Group, Is.EqualTo(expected));
    }

    [Test]
    public async Task GetAsync_MixedRows_CountsEachGroup()
    {
        // Arrange
        SetupRows(
            Row("LU0000000001", NavSyncStatusKind.New),
            Row("LU0000000002", NavSyncStatusKind.Changed, Nov20),
            Row("LU0000000003", NavSyncStatusKind.Processing, Nov20),
            Row("LU0000000004", NavSyncStatusKind.UpToDate, Nov27),
            Row("LU0000000005", NavSyncStatusKind.UpToDate, Nov27));

        // Act
        var overview = await CreateSut().GetAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(overview.Total, Is.EqualTo(5));
            Assert.That(overview.WillRaise, Is.EqualTo(2));
            Assert.That(overview.InRun, Is.EqualTo(1));
            Assert.That(overview.UpToDate, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task GetAsync_Row_KeepsEveryDetectorField()
    {
        // Arrange
        var row = Row("LU0240877869", NavSyncStatusKind.Changed, Nov20);
        SetupRows(row);

        // Act
        var fund = (await CreateSut().GetAsync()).Funds.Single();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(fund.Isin, Is.EqualTo(row.Isin));
            Assert.That(fund.Name, Is.EqualTo(row.Name));
            Assert.That(fund.CompanyName, Is.EqualTo(row.CompanyName));
            Assert.That(fund.LatestNavDate, Is.EqualTo(row.LatestNavDate));
            Assert.That(fund.LastProcessedNavDate, Is.EqualTo(row.LastProcessedNavDate));
            Assert.That(fund.Kind, Is.EqualTo(row.Kind));
        });
    }

    [Test]
    public async Task GetAsync_Rows_KeepsDetectorOrder()
    {
        // Arrange
        SetupRows(
            Row("LU0000000003", NavSyncStatusKind.UpToDate),
            Row("LU0000000001", NavSyncStatusKind.New),
            Row("LU0000000002", NavSyncStatusKind.Changed));

        // Act
        var overview = await CreateSut().GetAsync();

        // Assert
        Assert.That(overview.Funds.Select(f => f.Isin.Value),
            Is.EqualTo(new[] { "LU0000000003", "LU0000000001", "LU0000000002" }));
    }

    [Test]
    public async Task GetAsync_Always_StampsReadAtFromClock()
    {
        // Act
        var overview = await CreateSut().GetAsync();

        // Assert
        Assert.That(overview.ReadAt, Is.EqualTo(_clock.GetUtcNow()));
    }

    [Test]
    public async Task GetAsync_CompanyFilterSet_ReturnsIt()
    {
        // Act
        var overview = await CreateSut().GetAsync();

        // Assert
        Assert.That(overview.CompanyFilter, Is.EqualTo("Schroder"));
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task GetAsync_CompanyFilterBlank_ReturnsNull(string filter)
    {
        // Arrange
        _fixture.Inject(new NavSyncOptions { CompanyFilter = filter });

        // Act
        var overview = await CreateSut().GetAsync();

        // Assert
        Assert.That(overview.CompanyFilter, Is.Null);
    }

    [Test]
    public async Task GetAsync_NoFunds_ReturnsEmptyOverview()
    {
        // Act
        var overview = await CreateSut().GetAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(overview.Funds, Is.Empty);
            Assert.That(overview.Total, Is.Zero);
        });
    }

    [Test]
    public async Task GetAsync_Token_PassedToDetector()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        // Act
        await CreateSut().GetAsync(cts.Token);

        // Assert
        _detector.Verify(x => x.DescribeAsync(cts.Token), Times.Once);
    }

    [Test]
    public async Task GetAsync_YieldRaccoonChecked_StampsTheCheckTime()
    {
        // Arrange
        var checkedAt = new DateTimeOffset(2026, 12, 3, 6, 30, 0, TimeSpan.Zero);
        _checkTime.Setup(x => x.GetCheckedAtAsync(It.IsAny<CancellationToken>())).ReturnsAsync(checkedAt);

        // Act
        var overview = await CreateSut().GetAsync();

        // Assert
        Assert.That(overview.NavCheckedAt, Is.EqualTo(checkedAt));
    }

    [Test]
    public async Task GetAsync_NoCheckYet_LeavesCheckTimeNull()
    {
        // Arrange
        _checkTime.Setup(x => x.GetCheckedAtAsync(It.IsAny<CancellationToken>())).ReturnsAsync((DateTimeOffset?)null);

        // Act
        var overview = await CreateSut().GetAsync();

        // Assert
        Assert.That(overview.NavCheckedAt, Is.Null);
    }
}
