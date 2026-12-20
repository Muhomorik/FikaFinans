using System.Diagnostics;

namespace FikaFinans.Application.Settings;

/// <summary>
/// The NAV Sync rule: which company's funds the sync and the pipeline look at.
/// Knows nothing about where fund data comes from — that is <see cref="YieldRaccoonSettings"/>.
/// Stored on its own (<c>navsync.json</c> in WPF, the <c>NavSync</c> section in the Function
/// App) and built into <c>NavSyncOptions</c> at DI composition.
/// </summary>
[DebuggerDisplay("CompanyFilter = {CompanyFilter,nq}")]
public sealed record NavSyncSettings
{
    /// <summary>The company used when none is configured.</summary>
    public const string DefaultCompanyFilter = "Schroder";

    /// <summary>
    /// Company / asset-manager name to restrict detection to (exact, case-insensitive
    /// match on YR's <c>CompanyName</c>). Missing → <see cref="DefaultCompanyFilter"/>;
    /// an explicit empty value considers all companies.
    /// </summary>
    public string CompanyFilter { get; init; } = DefaultCompanyFilter;
}
