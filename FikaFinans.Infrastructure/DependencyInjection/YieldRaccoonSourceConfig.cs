using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Settings;
using FikaFinans.Infrastructure.YieldRaccoon;

namespace FikaFinans.Infrastructure.DependencyInjection;

/// <summary>
/// Maps <see cref="YieldRaccoonSettings"/> onto each <see cref="YieldRaccoonSource"/>: the
/// options its provider gets, and a <see cref="NavSourceInfo"/> describing it. Each source
/// reads only its own section.
/// </summary>
public static class YieldRaccoonSourceConfig
{
    /// <summary>The options for <see cref="YieldRaccoonSource.Sqlite"/>.</summary>
    public static YieldRaccoonDbOptions DbOptions(YieldRaccoonSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new YieldRaccoonDbOptions { YieldRaccoonDbPath = settings.Sqlite.YieldRaccoonDbPath };
    }

    /// <summary>
    /// The options for <see cref="YieldRaccoonSource.Backend"/>. The token scope depends on
    /// <paramref name="caller"/>: a user gets the delegated scope, the app the <c>.default</c> one.
    /// </summary>
    public static YieldRaccoonBackendOptions BackendOptions(YieldRaccoonSettings settings, YieldRaccoonBackendCaller caller)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new YieldRaccoonBackendOptions
        {
            BaseUrl = settings.Backend.BaseUrl,
            Scope = Scope(settings.Backend.ApiClientId, caller),
        };
    }

    private static string Scope(string? apiClientId, YieldRaccoonBackendCaller caller)
    {
        if (string.IsNullOrWhiteSpace(apiClientId))
            return string.Empty;

        var permission = caller switch
        {
            YieldRaccoonBackendCaller.User => "Funds.Read.Delegated",
            YieldRaccoonBackendCaller.App => ".default",
            _ => throw new ArgumentOutOfRangeException(nameof(caller), caller, "Unknown YieldRaccoon backend caller"),
        };
        return $"api://{apiClientId.Trim()}/{permission}";
    }

    /// <summary>
    /// Describes <paramref name="source"/>: configured when its own section has what it needs
    /// (a DB path for <see cref="YieldRaccoonSource.Sqlite"/>, a base URL for
    /// <see cref="YieldRaccoonSource.Backend"/>).
    /// </summary>
    public static NavSourceInfo Describe(YieldRaccoonSource source, YieldRaccoonSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return source switch
        {
            YieldRaccoonSource.Sqlite => Info("YieldRaccoon DB", settings.Sqlite.YieldRaccoonDbPath),
            YieldRaccoonSource.Backend => Info("YieldRaccoon backend", settings.Backend.BaseUrl),
            _ => throw new ArgumentOutOfRangeException(nameof(source), source, "Unknown YieldRaccoon source"),
        };
    }

    private static NavSourceInfo Info(string name, string? location) =>
        string.IsNullOrWhiteSpace(location)
            ? new NavSourceInfo(name, string.Empty, IsConfigured: false)
            : new NavSourceInfo(name, location, IsConfigured: true);
}
