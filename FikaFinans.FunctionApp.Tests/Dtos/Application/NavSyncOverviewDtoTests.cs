using System.Text.Json;

using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Domain.Identifiers;
using FikaFinans.FunctionApp.Dtos.Application;

namespace FikaFinans.FunctionApp.Tests.Dtos.Application;

[TestFixture]
[TestOf(typeof(NavSyncOverviewDto))]
public sealed class NavSyncOverviewDtoTests
{
    private static readonly DateTimeOffset ReadAt = new(2026, 12, 3, 8, 4, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Nov20 = new(2026, 11, 20, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Nov27 = new(2026, 11, 27, 0, 0, 0, TimeSpan.Zero);

    private static NavSyncOverviewFund Fund(string isin, NavSyncStatusKind kind, DateTimeOffset? lastProcessed = null) =>
        NavSyncOverviewFund.From(new NavSyncStatusRow(new Isin(isin), $"Fund {isin}", "Schroder", Nov27, lastProcessed, kind));

    private static NavSyncOverview Overview(params NavSyncOverviewFund[] funds) => new(ReadAt, "Schroder", funds);

    [Test]
    public void FromOverview_Overview_CopiesReadAtAndFilter()
    {
        // Act
        var dto = NavSyncOverviewDto.FromOverview(Overview());

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(dto.ReadAt, Is.EqualTo(ReadAt));
            Assert.That(dto.CompanyFilter, Is.EqualTo("Schroder"));
        });
    }

    [Test]
    public void FromOverview_MixedFunds_CopiesCounts()
    {
        // Arrange
        var overview = Overview(
            Fund("LU0000000001", NavSyncStatusKind.New),
            Fund("LU0000000002", NavSyncStatusKind.Changed, Nov20),
            Fund("LU0000000003", NavSyncStatusKind.Processing, Nov20),
            Fund("LU0000000004", NavSyncStatusKind.UpToDate, Nov27));

        // Act
        var dto = NavSyncOverviewDto.FromOverview(overview);

        // Assert
        Assert.That(dto.Counts, Is.EqualTo(new NavSyncCountsDto(Total: 4, WillRaise: 2, InRun: 1, UpToDate: 1)));
    }

    [Test]
    public void FromOverview_Fund_MapsEveryField()
    {
        // Arrange
        var overview = Overview(Fund("LU0240877869", NavSyncStatusKind.Changed, Nov20));

        // Act
        var fund = NavSyncOverviewDto.FromOverview(overview).Funds.Single();

        // Assert
        Assert.That(fund, Is.EqualTo(new NavSyncFundDto(
            Isin: "LU0240877869",
            Name: "Fund LU0240877869",
            CompanyName: "Schroder",
            LatestNavDate: new DateOnly(2026, 11, 27),
            LastProcessedNavDate: new DateOnly(2026, 11, 20),
            Status: "changed",
            Group: "willRaise")));
    }

    [Test]
    public void FromOverview_NeverProcessed_LastProcessedIsNull()
    {
        // Act
        var fund = NavSyncOverviewDto.FromOverview(Overview(Fund("LU0240877869", NavSyncStatusKind.New))).Funds.Single();

        // Assert
        Assert.That(fund.LastProcessedNavDate, Is.Null);
    }

    [TestCase(NavSyncStatusKind.New, "new", "willRaise")]
    [TestCase(NavSyncStatusKind.Changed, "changed", "willRaise")]
    [TestCase(NavSyncStatusKind.Processing, "processing", "inRun")]
    [TestCase(NavSyncStatusKind.UpToDate, "upToDate", "upToDate")]
    public void FromOverview_StatusKind_WritesCamelCaseStrings(NavSyncStatusKind kind, string status, string group)
    {
        // Act
        var fund = NavSyncOverviewDto.FromOverview(Overview(Fund("LU0240877869", kind, Nov27))).Funds.Single();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(fund.Status, Is.EqualTo(status));
            Assert.That(fund.Group, Is.EqualTo(group));
        });
    }

    [Test]
    public void FromOverview_Funds_KeepsOrder()
    {
        // Arrange
        var overview = Overview(
            Fund("LU0000000003", NavSyncStatusKind.UpToDate),
            Fund("LU0000000001", NavSyncStatusKind.New));

        // Act
        var dto = NavSyncOverviewDto.FromOverview(overview);

        // Assert
        Assert.That(dto.Funds.Select(f => f.Isin), Is.EqualTo(new[] { "LU0000000003", "LU0000000001" }));
    }

    [Test]
    public void FromOverview_Null_Throws()
    {
        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => NavSyncOverviewDto.FromOverview(null!));
    }

    [Test]
    public void FromOverview_SerializedWithWebDefaults_MatchesFrontendContract()
    {
        // Arrange — ASP.NET Core's IActionResult serializer uses the Web defaults (camelCase).
        var overview = Overview(Fund("LU0240877869", NavSyncStatusKind.New));

        // Act
        var json = JsonSerializer.Serialize(NavSyncOverviewDto.FromOverview(overview), JsonSerializerOptions.Web);

        // Assert
        const string expected =
            "{\"readAt\":\"2026-12-03T08:04:00+00:00\",\"companyFilter\":\"Schroder\"," +
            "\"counts\":{\"total\":1,\"willRaise\":1,\"inRun\":0,\"upToDate\":0}," +
            "\"funds\":[{\"isin\":\"LU0240877869\",\"name\":\"Fund LU0240877869\",\"companyName\":\"Schroder\"," +
            "\"latestNavDate\":\"2026-11-27\",\"lastProcessedNavDate\":null,\"status\":\"new\",\"group\":\"willRaise\"}]}";
        Assert.That(json, Is.EqualTo(expected));
    }
}
