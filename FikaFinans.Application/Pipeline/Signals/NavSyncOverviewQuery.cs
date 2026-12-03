namespace FikaFinans.Application.Pipeline.Signals;

/// <summary>
/// <see cref="INavSyncOverviewQuery"/> over <see cref="INavChangeDetector.DescribeAsync(CancellationToken)"/>:
/// groups each row and stamps the read time.
/// </summary>
public sealed class NavSyncOverviewQuery : INavSyncOverviewQuery
{
    private readonly INavChangeDetector _detector;
    private readonly NavSyncOptions _options;
    private readonly TimeProvider _clock;

    public NavSyncOverviewQuery(INavChangeDetector detector, NavSyncOptions options, TimeProvider clock)
    {
        _detector = detector ?? throw new ArgumentNullException(nameof(detector));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <inheritdoc />
    public async Task<NavSyncOverview> GetAsync(CancellationToken ct = default)
    {
        var rows = await _detector.DescribeAsync(ct).ConfigureAwait(false);
        var filter = string.IsNullOrWhiteSpace(_options.CompanyFilter) ? null : _options.CompanyFilter;
        return new NavSyncOverview(_clock.GetUtcNow(), filter, rows.Select(NavSyncOverviewFund.From).ToList());
    }
}
