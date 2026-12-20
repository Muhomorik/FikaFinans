using System.Diagnostics;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Identifiers;
using FikaFinans.Domain.Pipeline;

namespace FikaFinans.Application.Pipeline.Steps;

/// <summary>
/// The funds step 1 covers, as the source reports them now: every fund of the configured
/// company with its latest NAV date. A read for a view — nothing in it is stored.
/// </summary>
/// <param name="Week">
/// The week of the newest NAV date among <paramref name="Funds"/> — the latest week the
/// source has data for. <see cref="IsoWeek.Empty"/> when there are no funds.
/// </param>
/// <param name="Funds">One entry per fund in scope; empty when none belongs to the company.</param>
[DebuggerDisplay("{Week.Value,nq}: {Funds.Count} fund(s)")]
public sealed record Step01Universe(IsoWeek Week, IReadOnlyList<Step01Fund> Funds);

/// <summary>One fund in <see cref="Step01Universe"/>.</summary>
/// <param name="Isin">The fund's ISIN — its id everywhere in the pipeline.</param>
/// <param name="Name">The display name the NAV source reports.</param>
/// <param name="Category">The fund's category from its metadata; empty when the source has none.</param>
/// <param name="LatestNavDate">The newest trading date the source has for the fund.</param>
/// <param name="Company">The fund's company as the NAV source spells it; names the fund's progress partition.</param>
[DebuggerDisplay("{Isin.Value,nq} {Name,nq} @ {LatestNavDate.Date,nq:yyyy-MM-dd}")]
public sealed record Step01Fund(Isin Isin, string Name, string Category, DateTimeOffset LatestNavDate, Company Company);
