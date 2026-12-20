using System.Diagnostics;
using System.Text.Json;

using FikaFinans.Application.Pipeline.Signals;
using FundCompany = FikaFinans.Domain.Funds.Company;
using FikaFinans.Domain.Identifiers;

namespace FikaFinans.Infrastructure.Pipeline.Signals;

/// <summary>
/// The <c>pipeline-start</c> queue message: a <see cref="NavChangeSignal"/> as camelCase JSON,
/// <c>{"isin":…,"navDate":…,"company":…}</c>. A signal, not a payload: Step 1 fetches the
/// fund's data itself. The NAV check timer writes it; the Step 1 queue trigger reads it.
/// </summary>
[DebuggerDisplay("{Isin,nq} @ {NavDate.Date,nq:yyyy-MM-dd}")]
public sealed record NavChangeMessage(string Isin, DateTimeOffset NavDate, string Company)
{
    /// <summary>The wire format both sides use: camelCase, as everywhere else on the wire.</summary>
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web);

    /// <summary>The message for <paramref name="signal"/>.</summary>
    public static NavChangeMessage From(NavChangeSignal signal) =>
        new(signal.Isin.Value, signal.NavDate, signal.Company.Value);

    /// <summary>The signal back, for the queue trigger.</summary>
    public NavChangeSignal ToSignal() => new(new Isin(Isin), NavDate, FundCompany.From(Company));
}
