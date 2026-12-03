using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Domain.Identifiers;

using NLog;

namespace FikaFinans.Infrastructure.Pipeline.Signals;

/// <summary>
/// <see cref="ILatestNavProvider"/> for the Function App: reads latest NAV dates from the
/// YieldRaccoon backend. <b>Placeholder</b> — returns a few hard-coded Schroder funds until
/// the backend endpoint exists.
/// </summary>
public sealed class YieldRaccoonBackendNavProvider : ILatestNavProvider
{
    // Same Schroder funds as the WPF NAV Sync designer data.
    private static readonly DateTimeOffset FakeNavDate = new(2026, 11, 27, 0, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<FundNavInfo> FakeFunds =
    [
        new(new Isin("LU0240877869"), FakeNavDate, "Schroder", "Schroder ISF Global Smlr Coms A Acc USD"),
        new(new Isin("LU1983299162"), FakeNavDate, "Schroder", "Schroder ISF Glbl Alt Engy A Acc USD"),
        new(new Isin("LU0228659784"), FakeNavDate, "Schroder", "Schroder ISF BIC A Acc USD"),
    ];

    private readonly ILogger _logger;

    public YieldRaccoonBackendNavProvider(ILogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<FundNavInfo>> GetLatestNavDatesAsync(CancellationToken ct = default)
    {
        // TODO: GET {BackendApiUrl}/api/funds/latest-nav once the YR backend exposes it.
        _logger.Warn("YR backend NAV read is a placeholder — returning {0} fake fund(s)", FakeFunds.Count);
        return Task.FromResult(FakeFunds);
    }
}
