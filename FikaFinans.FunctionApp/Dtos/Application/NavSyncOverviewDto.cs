using System.Diagnostics;
using System.Text.Json;

using FikaFinans.Application.Pipeline.Signals;

namespace FikaFinans.FunctionApp.Dtos.Application;

/// <summary>
/// JSON contract for <c>GET /api/nav-sync</c>: the shared <see cref="NavSyncOverview"/>
/// shaped for the web frontend (<c>frontend/lib/types.ts</c>). Converted late, here at the Function App's edge.
/// </summary>
/// <param name="ReadAt">When the overview was read (UTC).</param>
/// <param name="Company">The company the funds are filtered to, or <c>null</c> for all.</param>
/// <param name="Counts">How many funds sit in each filter group.</param>
/// <param name="Steps">The eight per-fund pipeline steps, in order. Each fund's <c>Steps</c> lines up with these.</param>
/// <param name="Funds">One row per fund, in the detector's order.</param>
/// <param name="NavCheckedAt">When the NAV check timer last read YieldRaccoon (UTC), or <c>null</c>
/// before the first check. The page shows it, as <see cref="ReadAt"/> only says when this answer was built.</param>
[DebuggerDisplay("{Counts.Total} fund(s) @ {ReadAt,nq}")]
public sealed record NavSyncOverviewDto(
    DateTimeOffset ReadAt,
    string? Company,
    NavSyncCountsDto Counts,
    IReadOnlyList<NavSyncStepDto> Steps,
    IReadOnlyList<NavSyncFundDto> Funds,
    DateTimeOffset? NavCheckedAt)
{
    // The per-fund steps the web page shows: Data loader to Recommender. Steps 9 and 10 work on the whole universe.
    private static readonly IReadOnlyList<NavSyncStepDto> FundSteps =
    [
        new(1, "Data loader"),
        new(2, "Metrics calculator"),
        new(3, "Macro analyst"),
        new(4, "Signal scorer"),
        new(5, "Macro aligner"),
        new(6, "Catalyst tagger"),
        new(7, "Thesis validator"),
        new(8, "Recommender"),
    ];

    /// <summary>Shape and naming only — no rules; the grouping already happened in Application.</summary>
    public static NavSyncOverviewDto FromOverview(NavSyncOverview overview)
    {
        ArgumentNullException.ThrowIfNull(overview);

        return new NavSyncOverviewDto(
            overview.ReadAt,
            overview.CompanyFilter,
            new NavSyncCountsDto(overview.Total, overview.WillRaise, overview.InRun, overview.UpToDate),
            FundSteps,
            overview.Funds.Select(FromFund).ToList(),
            overview.NavCheckedAt);
    }

    private static NavSyncFundDto FromFund(NavSyncOverviewFund fund) =>
        new(fund.Isin.Value,
            fund.Name,
            fund.CompanyName,
            DateOf(fund.LatestNavDate),
            fund.LastProcessedNavDate is { } processed ? DateOf(processed) : null,
            CamelCase(fund.Kind),
            fund.Steps?.Select(CamelCase).ToList());

    // NAV dates are trading days — the time part carries nothing, so the wire gets "yyyy-MM-dd".
    private static DateOnly DateOf(DateTimeOffset value) => DateOnly.FromDateTime(value.DateTime);

    // Explicit strings keep the contract independent of the host's enum converter settings.
    private static string CamelCase<TEnum>(TEnum value) where TEnum : struct, Enum =>
        JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
}

/// <summary>Fund counts per filter pill on the NAV Sync page.</summary>
/// <param name="Total">Every fund in the overview.</param>
/// <param name="Waiting">New NAV, or never analysed.</param>
/// <param name="Analysing">A pipeline run is going.</param>
/// <param name="UpToDate">The latest NAV is analysed.</param>
public sealed record NavSyncCountsDto(int Total, int Waiting, int Analysing, int UpToDate);

/// <summary>One per-fund pipeline step, named once at the top level of the overview.</summary>
/// <param name="Number">1 to 8.</param>
/// <param name="Name">Display name, e.g. "Data loader".</param>
public sealed record NavSyncStepDto(int Number, string Name);

/// <summary>One fund row of the NAV Sync overview.</summary>
/// <param name="Isin">The fund's ISIN.</param>
/// <param name="Name">Fund display name.</param>
/// <param name="CompanyName">Fund company.</param>
/// <param name="LatestNavDate">Latest NAV date in YieldRaccoon.</param>
/// <param name="LastAnalysedNavDate">NAV date the pipeline last finished, or <c>null</c> if never.</param>
/// <param name="Status">camelCase <see cref="NavSyncStatusKind"/>: <c>new</c>, <c>changed</c>, <c>upToDate</c>, <c>processing</c>.</param>
/// <param name="Steps">One state per top-level step (<c>done</c>, <c>running</c>, <c>failed</c>, <c>pending</c>), or <c>null</c> when unknown or never run.</param>
[DebuggerDisplay("{Isin,nq} {Status,nq}")]
public sealed record NavSyncFundDto(
    string Isin,
    string Name,
    string CompanyName,
    DateOnly LatestNavDate,
    DateOnly? LastAnalysedNavDate,
    string Status,
    IReadOnlyList<string>? Steps);
