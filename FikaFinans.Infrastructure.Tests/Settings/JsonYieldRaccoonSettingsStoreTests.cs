using FikaFinans.Application.Settings;
using FikaFinans.Infrastructure.Settings;
using Moq;
using NLog;

namespace FikaFinans.Infrastructure.Tests.Settings;

/// <summary>
/// The SUT works on a real folder (a fresh temp directory per test), so it is built with
/// <c>new</c>: the directory is a plain string AutoFixture can't pick meaningfully.
/// </summary>
[TestFixture]
[TestOf(typeof(JsonYieldRaccoonSettingsStore))]
public sealed class JsonYieldRaccoonSettingsStoreTests
{
    private const string DbPath = @"C:\yr\YieldRaccoon.db";

    private string _dir = null!;
    private Mock<ILogger> _logger = null!;

    [SetUp]
    public void SetUp()
    {
        _dir = Path.Combine(Path.GetTempPath(), "fikafinans-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _logger = new Mock<ILogger>();
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_dir, recursive: true);

    private JsonYieldRaccoonSettingsStore CreateSut() => new(_logger.Object, _dir);

    private string FilePath => Path.Combine(_dir, JsonYieldRaccoonSettingsStore.FileName);

    private void WriteLegacySettingsJson(string navSyncJson) =>
        File.WriteAllText(Path.Combine(_dir, "settings.json"), $$"""{ "schemaVersion": 2, "navSync": {{navSyncJson}} }""");

    [Test]
    public void FilePath_IsYieldRaccoonJsonInTheGivenDirectory()
    {
        // Act
        var path = CreateSut().FilePath;

        // Assert
        Assert.That(path, Is.EqualTo(FilePath));
    }

    [Test]
    public void Load_NoFileAndNoLegacy_ReturnsEmptySectionsAndWritesTheFile()
    {
        // Act
        var settings = CreateSut().Load();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(settings, Is.EqualTo(new YieldRaccoonSettings()));
            Assert.That(File.Exists(FilePath), Is.True);
        });
    }

    [Test]
    public void Load_NoFile_MigratesLegacyDbPathIntoSqliteSection()
    {
        // Arrange
        WriteLegacySettingsJson("""{ "yieldRaccoonDbPath": "C:\\yr\\YieldRaccoon.db", "companyFilter": "Carnegie" }""");

        // Act
        var settings = CreateSut().Load();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(settings.Sqlite.YieldRaccoonDbPath, Is.EqualTo(DbPath));
            Assert.That(settings.Backend, Is.EqualTo(new YieldRaccoonBackendSettings()));
            Assert.That(File.ReadAllText(FilePath), Does.Not.Contain("Carnegie"), "the filter is not ours");
        });
    }

    [Test]
    public void Load_FileExists_IgnoresLegacy()
    {
        // Arrange
        WriteLegacySettingsJson("""{ "yieldRaccoonDbPath": "C:\\old.db" }""");
        File.WriteAllText(FilePath, """{ "sqlite": { "yieldRaccoonDbPath": "C:\\new.db" } }""");

        // Act
        var settings = CreateSut().Load();

        // Assert
        Assert.That(settings.Sqlite.YieldRaccoonDbPath, Is.EqualTo(@"C:\new.db"));
    }

    [TestCase("{}")]
    [TestCase("""{ "sqlite": null, "backend": null }""")]
    [TestCase("""{ "sqlite": { "yieldRaccoonDbPath": null }, "backend": { "baseUrl": null, "tenantId": null, "apiClientId": null, "clientAppId": null } }""")]
    public void Load_DataMissingFromFile_FallsBackToEmptySections(string json)
    {
        // Arrange
        File.WriteAllText(FilePath, json);

        // Act
        var settings = CreateSut().Load();

        // Assert
        Assert.That(settings, Is.EqualTo(new YieldRaccoonSettings()));
    }

    [Test]
    public void Load_CorruptFile_ReturnsDefaultsAndLogsError()
    {
        // Arrange
        File.WriteAllText(FilePath, "{ not json");

        // Act
        var settings = CreateSut().Load();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(settings, Is.EqualTo(new YieldRaccoonSettings()));
            Assert.That(_logger.Invocations.Count(i => i.Method.Name == nameof(ILogger.Error)), Is.EqualTo(1));
        });
    }

    [Test]
    public void Save_ThenLoad_ReturnsTheSavedSettings()
    {
        // Arrange
        var sut = CreateSut();
        var saved = new YieldRaccoonSettings
        {
            Sqlite = new YieldRaccoonDbSettings { YieldRaccoonDbPath = DbPath },
            Backend = new YieldRaccoonBackendSettings
            {
                BaseUrl = "https://yr.example",
                TenantId = "00000000-0000-0000-0000-000000000001",
                ApiClientId = "00000000-0000-0000-0000-000000000002",
                ClientAppId = "00000000-0000-0000-0000-000000000003",
            },
        };

        // Act
        sut.Save(saved);
        var loaded = sut.Load();

        // Assert
        Assert.That(loaded, Is.EqualTo(saved));
    }

    [Test]
    public void Load_OldApiKeyInFile_IsIgnoredAndDroppedOnSave()
    {
        // Arrange
        File.WriteAllText(FilePath, """{ "backend": { "baseUrl": "https://yr.example", "apiKey": "old-key" } }""");
        var sut = CreateSut();

        // Act
        var settings = sut.Load();
        sut.Save(settings);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(settings.Backend.BaseUrl, Is.EqualTo("https://yr.example"));
            Assert.That(File.ReadAllText(FilePath), Does.Not.Contain("apiKey").And.Not.Contain("old-key"));
        });
    }
}
