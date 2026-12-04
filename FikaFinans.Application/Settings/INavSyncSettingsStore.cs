namespace FikaFinans.Application.Settings;

/// <summary>
/// Port for loading/saving <see cref="NavSyncSettings"/> (the company filter). Separate from
/// <see cref="IYieldRaccoonSettingsStore"/>: the filter and the data source are unrelated.
/// Apply-on-restart, like <see cref="IAppSettingsStore"/>.
/// </summary>
public interface INavSyncSettingsStore
{
    /// <summary>Absolute path to the on-disk file (exposed so the UI can show it).</summary>
    string FilePath { get; }

    /// <summary>
    /// Returns the current settings. Missing file → defaults (written to disk); missing or
    /// unreadable data → defaults, never an exception.
    /// </summary>
    NavSyncSettings Load();

    /// <summary>Persists the settings. Caller is responsible for prompting the user to restart.</summary>
    void Save(NavSyncSettings settings);
}
