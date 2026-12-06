namespace FikaFinans.Infrastructure.YieldRaccoon;

/// <summary>
/// Wire shape of the YieldRaccoon backend's <c>GET /api/fund-nav/latest</c> (camelCase JSON).
/// </summary>
/// <param name="ReadAt">When the backend read the data, UTC.</param>
/// <param name="Funds">One entry per fund with at least one NAV date; never null on the wire.</param>
public sealed record LatestNavResponseDto(DateTimeOffset? ReadAt, IReadOnlyList<LatestNavFundDto>? Funds);

/// <summary>One fund's latest NAV date, as the backend sends it.</summary>
/// <param name="Isin">The fund's ISIN.</param>
/// <param name="Name">Fund name; <c>""</c> when unknown.</param>
/// <param name="CompanyName">Fund company; <c>""</c> when unknown.</param>
/// <param name="NavDate">Latest NAV date, <c>yyyy-MM-dd</c>.</param>
public sealed record LatestNavFundDto(string Isin, string? Name, string? CompanyName, DateOnly NavDate);
