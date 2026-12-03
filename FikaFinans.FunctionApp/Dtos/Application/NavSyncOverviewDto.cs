using System.Diagnostics;
using System.Text.Json;

using FikaFinans.Application.Pipeline.Signals;

namespace FikaFinans.FunctionApp.Dtos.Application;

/// <summary>
/// JSON contract for <c>GET /api/nav-sync</c>: the shared <see cref="NavSyncOverview"/>
/// shaped for the frontend. Converted late, here at the Function App's edge.
/// </summary>
/// <param name="ReadAt">When the overview was read (UTC).</param>
/// <param name="CompanyFilter">The company the funds are filtered to, or <c>null</c> for all.</param>
/// <param name="Counts">How many funds sit in each group.</param>
/// <param name="Funds">One row per fund, in the detector's order.</param>
[DebuggerDisplay("{Counts.Total} fund(s) @ {ReadAt,nq}")]
public sealed record NavSyncOverviewDto(
    DateTimeOffset ReadAt,
    string? CompanyFilter,
    NavSyncCountsDto Counts,
    IReadOnlyList<NavSyncFundDto> Funds)
{
    /// <summary>Shape and naming only — no rules; the grouping already happened in Application.</summary>
    public static NavSyncOverviewDto FromOverview(NavSyncOverview overview)
    {
        ArgumentNullException.ThrowIfNull(overview);

        return new NavSyncOverviewDto(
            overview.ReadAt,
            overview.CompanyFilter,
            new NavSyncCountsDto(overview.Total, overview.WillRaise, overview.InRun, overview.UpToDate),
            overview.Funds.Select(FromFund).ToList());
    }

    private static NavSyncFundDto FromFund(NavSyncOverviewFund fund) =>
        new(fund.Isin.Value,
            fund.Name,
            fund.CompanyName,
            DateOf(fund.LatestNavDate),
            fund.LastProcessedNavDate is { } processed ? DateOf(processed) : null,
            CamelCase(fund.Kind),
            CamelCase(fund.Group));

    // NAV dates are trading days — the time part carries nothing, so the wire gets "yyyy-MM-dd".
    private static DateOnly DateOf(DateTimeOffset value) => DateOnly.FromDateTime(value.DateTime);

    // Explicit strings keep the contract independent of the host's enum converter settings.
    private static string CamelCase<TEnum>(TEnum value) where TEnum : struct, Enum =>
        JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
}

/// <summary>Fund counts per NAV Sync group.</summary>
/// <param name="Total">Every fund in the overview.</param>
/// <param name="WillRaise">New or changed NAV — Raise would signal them.</param>
/// <param name="InRun">Being processed by a pipeline run.</param>
/// <param name="UpToDate">Already processed at the latest NAV.</param>
public sealed record NavSyncCountsDto(int Total, int WillRaise, int InRun, int UpToDate);

/// <summary>One fund row of the NAV Sync overview.</summary>
/// <param name="Isin">The fund's ISIN.</param>
/// <param name="Name">Fund display name.</param>
/// <param name="CompanyName">Fund company.</param>
/// <param name="LatestNavDate">Latest NAV date in YieldRaccoon.</param>
/// <param name="LastProcessedNavDate">NAV date the pipeline last finished, or <c>null</c> if never.</param>
/// <param name="Status">camelCase <see cref="NavSyncStatusKind"/>: <c>new</c>, <c>changed</c>, <c>upToDate</c>, <c>processing</c>.</param>
/// <param name="Group">camelCase <see cref="NavSyncFundGroup"/>: <c>willRaise</c>, <c>inRun</c>, <c>upToDate</c>.</param>
[DebuggerDisplay("{Isin,nq} {Status,nq} → {Group,nq}")]
public sealed record NavSyncFundDto(
    string Isin,
    string Name,
    string CompanyName,
    DateOnly LatestNavDate,
    DateOnly? LastProcessedNavDate,
    string Status,
    string Group);
