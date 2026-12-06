using FikaFinans.Application.Settings;
using NLog;

namespace FikaFinans.Infrastructure.Settings;

/// <summary>
/// Loads and persists <see cref="YieldRaccoonSettings"/> as <c>yieldraccoon.json</c> next to
/// <c>settings.json</c>. On first load it migrates the YieldRaccoon DB path from the old
/// <c>navSync</c> section of <c>settings.json</c> into the <c>sqlite</c> section.
/// </summary>
/// <param name="logger">NLog logger.</param>
/// <param name="directory">The folder holding the settings files (<c>%LOCALAPPDATA%\FikaFinans</c>).</param>
public sealed class JsonYieldRaccoonSettingsStore(ILogger logger, string directory) : IYieldRaccoonSettingsStore
{
    /// <summary>The file name, next to <c>settings.json</c>.</summary>
    public const string FileName = "yieldraccoon.json";

    private readonly ILogger _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private readonly string _directory = directory ?? throw new ArgumentNullException(nameof(directory));

    /// <inheritdoc />
    public string FilePath { get; } = Path.Combine(directory, FileName);

    /// <inheritdoc />
    public YieldRaccoonSettings Load()
    {
        if (!File.Exists(FilePath))
        {
            var first = Migrate();
            _logger.Info("{0} not found — writing first-run settings", FilePath);
            Save(first);
            return first;
        }

        return Complete(JsonSettingsFile.TryRead<YieldRaccoonSettings>(_logger, FilePath));
    }

    /// <inheritdoc />
    public void Save(YieldRaccoonSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        JsonSettingsFile.Write(FilePath, settings);
        _logger.Info("Saved {0}", FilePath);
    }

    private YieldRaccoonSettings Migrate()
    {
        var legacyPath = JsonSettingsFile.ReadLegacyNavSyncValue(_logger, _directory, "yieldRaccoonDbPath");
        return string.IsNullOrWhiteSpace(legacyPath)
            ? new YieldRaccoonSettings()
            : new YieldRaccoonSettings { Sqlite = new YieldRaccoonDbSettings { YieldRaccoonDbPath = legacyPath } };
    }

    // Explicit JSON nulls are missing data: every section and value falls back to empty.
    private static YieldRaccoonSettings Complete(YieldRaccoonSettings? loaded) => new()
    {
        Sqlite = new YieldRaccoonDbSettings
        {
            YieldRaccoonDbPath = loaded?.Sqlite?.YieldRaccoonDbPath ?? string.Empty,
        },
        Backend = new YieldRaccoonBackendSettings
        {
            BaseUrl = loaded?.Backend?.BaseUrl ?? string.Empty,
            TenantId = loaded?.Backend?.TenantId ?? string.Empty,
            ApiClientId = loaded?.Backend?.ApiClientId ?? string.Empty,
            ClientAppId = loaded?.Backend?.ClientAppId ?? string.Empty,
        },
    };
}
