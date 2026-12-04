using System.Text.Json;
using System.Text.Json.Nodes;
using NLog;

namespace FikaFinans.Infrastructure.Settings;

/// <summary>
/// Shared plumbing for the small JSON settings files next to <c>settings.json</c>: camelCase,
/// indented, atomic writes, and reads that never throw (missing or unreadable → <c>null</c>).
/// </summary>
internal static class JsonSettingsFile
{
    /// <summary>The settings file the split-out sections used to live in.</summary>
    public const string LegacySettingsFileName = "settings.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>
    /// Reads <paramref name="path"/>, or returns <c>null</c> when it is missing or unreadable
    /// (logged as an error). Missing properties keep the record's defaults.
    /// </summary>
    public static T? TryRead<T>(ILogger logger, string path) where T : class
    {
        if (!File.Exists(path)) return null;

        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOptions);
        }
        catch (Exception ex)
        {
            logger.Error(ex, "Failed to read {0} — falling back to defaults", path);
            return null;
        }
    }

    /// <summary>Writes <paramref name="value"/> to <paramref name="path"/> via a temp file, so a crash never leaves half a file.</summary>
    public static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, JsonOptions));
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>
    /// One value from the old <c>navSync</c> section of <c>settings.json</c> in
    /// <paramref name="directory"/>, or <c>null</c> when it isn't there. Used once, to migrate
    /// into the split files; never throws.
    /// </summary>
    public static string? ReadLegacyNavSyncValue(ILogger logger, string directory, string key)
    {
        var path = Path.Combine(directory, LegacySettingsFileName);
        if (!File.Exists(path)) return null;

        try
        {
            var value = JsonNode.Parse(File.ReadAllText(path))?["navSync"]?[key];
            return value?.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;
        }
        catch (Exception ex)
        {
            logger.Warn(ex, "Could not read legacy navSync.{0} from {1}", key, path);
            return null;
        }
    }
}
