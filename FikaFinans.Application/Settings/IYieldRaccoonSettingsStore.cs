namespace FikaFinans.Application.Settings;

/// <summary>
/// Port for loading/saving <see cref="YieldRaccoonSettings"/> (where YieldRaccoon data is read
/// from, one section per source). Separate from <see cref="INavSyncSettingsStore"/>: the data
/// source and the filter are unrelated. Apply-on-restart, like <see cref="IAppSettingsStore"/>.
/// </summary>
public interface IYieldRaccoonSettingsStore
{
    /// <summary>Absolute path to the on-disk file (exposed so the UI can show it).</summary>
    string FilePath { get; }

    /// <summary>
    /// Returns the current settings. Missing file → defaults (written to disk); missing or
    /// unreadable data → defaults, never an exception.
    /// </summary>
    YieldRaccoonSettings Load();

    /// <summary>Persists the settings. Caller is responsible for prompting the user to restart.</summary>
    void Save(YieldRaccoonSettings settings);
}
