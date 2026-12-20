using FikaFinans.Application.Settings;
using NLog;

namespace FikaFinans.Infrastructure.Settings;

/// <summary>
/// Loads and persists <see cref="NavSyncSettings"/> as <c>navsync.json</c> next to
/// <c>settings.json</c>. On first load it migrates the company filter from the old
/// <c>navSync</c> section of <c>settings.json</c>.
/// </summary>
/// <param name="logger">NLog logger.</param>
/// <param name="directory">The folder holding the settings files (<c>%LOCALAPPDATA%\FikaFinans</c>).</param>
public sealed class JsonNavSyncSettingsStore(ILogger logger, string directory) : INavSyncSettingsStore
{
    /// <summary>The file name, next to <c>settings.json</c>.</summary>
    public const string FileName = "navsync.json";

    private readonly ILogger _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private readonly string _directory = directory ?? throw new ArgumentNullException(nameof(directory));

    /// <inheritdoc />
    public string FilePath { get; } = Path.Combine(directory, FileName);

    /// <inheritdoc />
    public NavSyncSettings Load()
    {
        if (!File.Exists(FilePath))
        {
            var first = Migrate();
            _logger.Info("{0} not found — writing first-run settings (company '{1}')", FilePath, first.CompanyFilter);
            Save(first);
            return first;
        }

        var loaded = JsonSettingsFile.TryRead<NavSyncSettings>(_logger, FilePath) ?? new NavSyncSettings();

        // An explicit JSON null is missing data, not "all companies".
        return loaded.CompanyFilter is null
            ? loaded with { CompanyFilter = NavSyncSettings.DefaultCompanyFilter }
            : loaded;
    }

    /// <inheritdoc />
    public void Save(NavSyncSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        JsonSettingsFile.Write(FilePath, settings);
        _logger.Info("Saved {0} (company '{1}')", FilePath, settings.CompanyFilter);
    }

    // Blank was the old first-run default, not a choice — so only a real name carries over.
    private NavSyncSettings Migrate()
    {
        var legacy = JsonSettingsFile.ReadLegacyNavSyncValue(_logger, _directory, "companyFilter");
        return string.IsNullOrWhiteSpace(legacy)
            ? new NavSyncSettings()
            : new NavSyncSettings { CompanyFilter = legacy };
    }
}
