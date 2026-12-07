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
            Assert.That(dto.Company, Is.EqualTo("Schroder"));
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
        Assert.That(dto.Counts, Is.EqualTo(new NavSyncCountsDto(Total: 4, Waiting: 2, Analysing: 1, UpToDate: 1)));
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
            LastAnalysedNavDate: new DateOnly(2026, 11, 20),
            Status: "changed",
            Steps: null)));
    }

    [Test]
    public void FromOverview_FundWithStepStates_WritesCamelCaseStrings()
    {
        // Arrange
        NavSyncStepState[] states = [.. Enumerable.Repeat(NavSyncStepState.Done, 5), NavSyncStepState.Running, NavSyncStepState.Pending, NavSyncStepState.Failed];
        var row = new NavSyncStatusRow(new Isin("LU0240877869"), "Fund", "Schroder", Nov27, Nov20, NavSyncStatusKind.Processing, states);

        // Act
        var fund = NavSyncOverviewDto.FromOverview(Overview(NavSyncOverviewFund.From(row))).Funds.Single();

        // Assert
        Assert.That(fund.Steps, Is.EqualTo(new[] { "done", "done", "done", "done", "done", "running", "pending", "failed" }));
    }

    [Test]
    public void FromOverview_NeverProcessed_LastProcessedIsNull()
    {
        // Act
        var fund = NavSyncOverviewDto.FromOverview(Overview(Fund("LU0240877869", NavSyncStatusKind.New))).Funds.Single();

        // Assert
        Assert.That(fund.LastAnalysedNavDate, Is.Null);
    }

    [TestCase(NavSyncStatusKind.New, "new")]
    [TestCase(NavSyncStatusKind.Changed, "changed")]
    [TestCase(NavSyncStatusKind.Processing, "processing")]
    [TestCase(NavSyncStatusKind.UpToDate, "upToDate")]
    public void FromOverview_StatusKind_WritesCamelCaseString(NavSyncStatusKind kind, string status)
    {
        // Act
        var fund = NavSyncOverviewDto.FromOverview(Overview(Fund("LU0240877869", kind, Nov27))).Funds.Single();

        // Assert
        Assert.That(fund.Status, Is.EqualTo(status));
    }

    [Test]
    public void FromOverview_Overview_ListsTheEightStepsInOrder()
    {
        // Act
        var steps = NavSyncOverviewDto.FromOverview(Overview()).Steps;

        // Assert
        Assert.That(steps.Select(s => s.Number), Is.EqualTo(Enumerable.Range(1, 8)));
        Assert.That(steps.Select(s => s.Name), Is.EqualTo(new[]
        {
            "Data loader", "Metrics calculator", "Macro analyst", "Signal scorer",
            "Macro aligner", "Catalyst tagger", "Thesis validator", "Recommender",
        }));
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
            "{\"readAt\":\"2026-12-03T08:04:00+00:00\",\"company\":\"Schroder\"," +
            "\"counts\":{\"total\":1,\"waiting\":1,\"analysing\":0,\"upToDate\":0}," +
            "\"steps\":[{\"number\":1,\"name\":\"Data loader\"},{\"number\":2,\"name\":\"Metrics calculator\"}," +
            "{\"number\":3,\"name\":\"Macro analyst\"},{\"number\":4,\"name\":\"Signal scorer\"}," +
            "{\"number\":5,\"name\":\"Macro aligner\"},{\"number\":6,\"name\":\"Catalyst tagger\"}," +
            "{\"number\":7,\"name\":\"Thesis validator\"},{\"number\":8,\"name\":\"Recommender\"}]," +
            "\"funds\":[{\"isin\":\"LU0240877869\",\"name\":\"Fund LU0240877869\",\"companyName\":\"Schroder\"," +
            "\"latestNavDate\":\"2026-11-27\",\"lastAnalysedNavDate\":null,\"status\":\"new\",\"steps\":null}],\"navCheckedAt\":null}";
        Assert.That(json, Is.EqualTo(expected));
    }

    [Test]
    public void FromOverview_CheckedOverview_CopiesNavCheckedAt()
    {
        // Arrange
        var checkedAt = new DateTimeOffset(2026, 12, 3, 6, 30, 0, TimeSpan.Zero);

        // Act
        var dto = NavSyncOverviewDto.FromOverview(new NavSyncOverview(ReadAt, "Schroder", [], checkedAt));

        // Assert
        Assert.That(dto.NavCheckedAt, Is.EqualTo(checkedAt));
    }

    [Test]
    public void FromOverview_NoCheckYet_NavCheckedAtIsNullOnTheWire()
    {
        // Act
        var dto = NavSyncOverviewDto.FromOverview(Overview());
        var json = JsonSerializer.Serialize(dto, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        // Assert — the frontend reads null as "no YR check yet".
        Assert.That(json, Does.Contain("\"navCheckedAt\":null"));
    }
}
