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
[TestOf(typeof(JsonNavSyncSettingsStore))]
public sealed class JsonNavSyncSettingsStoreTests
{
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

    private JsonNavSyncSettingsStore CreateSut() => new(_logger.Object, _dir);

    private string FilePath => Path.Combine(_dir, JsonNavSyncSettingsStore.FileName);

    private void WriteLegacySettingsJson(string navSyncJson) =>
        File.WriteAllText(Path.Combine(_dir, "settings.json"), $$"""{ "schemaVersion": 2, "navSync": {{navSyncJson}} }""");

    [Test]
    public void FilePath_IsNavSyncJsonInTheGivenDirectory()
    {
        // Act
        var path = CreateSut().FilePath;

        // Assert
        Assert.That(path, Is.EqualTo(FilePath));
    }

    [Test]
    public void Load_NoFileAndNoLegacy_ReturnsSchroderAndWritesTheFile()
    {
        // Act
        var settings = CreateSut().Load();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(settings.CompanyFilter, Is.EqualTo("Schroder"));
            Assert.That(File.Exists(FilePath), Is.True);
        });
    }

    [Test]
    public void Load_NoFile_MigratesLegacyCompanyFromSettingsJson()
    {
        // Arrange
        WriteLegacySettingsJson("""{ "yieldRaccoonDbPath": "C:\\yr.db", "companyFilter": "Carnegie" }""");

        // Act
        var settings = CreateSut().Load();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(settings.CompanyFilter, Is.EqualTo("Carnegie"));
            Assert.That(File.ReadAllText(FilePath), Does.Contain("Carnegie"));
        });
    }

    [Test]
    public void Load_NoFile_LegacyCompanyBlank_UsesSchroder()
    {
        // Arrange — blank was the old first-run default, not a choice.
        WriteLegacySettingsJson("""{ "companyFilter": "" }""");

        // Act
        var settings = CreateSut().Load();

        // Assert
        Assert.That(settings.CompanyFilter, Is.EqualTo("Schroder"));
    }

    [Test]
    public void Load_FileExists_IgnoresLegacy()
    {
        // Arrange
        WriteLegacySettingsJson("""{ "companyFilter": "Carnegie" }""");
        File.WriteAllText(FilePath, """{ "companyFilter": "Handelsbanken" }""");

        // Act
        var settings = CreateSut().Load();

        // Assert
        Assert.That(settings.CompanyFilter, Is.EqualTo("Handelsbanken"));
    }

    [Test]
    public void Load_FileExplicitlyEmpty_KeepsEmptyForAllCompanies()
    {
        // Arrange
        File.WriteAllText(FilePath, """{ "companyFilter": "" }""");

        // Act
        var settings = CreateSut().Load();

        // Assert
        Assert.That(settings.CompanyFilter, Is.Empty);
    }

    [TestCase("{}")]
    [TestCase("""{ "companyFilter": null }""")]
    public void Load_CompanyMissingFromFile_UsesSchroder(string json)
    {
        // Arrange
        File.WriteAllText(FilePath, json);

        // Act
        var settings = CreateSut().Load();

        // Assert
        Assert.That(settings.CompanyFilter, Is.EqualTo("Schroder"));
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
            Assert.That(settings, Is.EqualTo(new NavSyncSettings()));
            Assert.That(_logger.Invocations.Count(i => i.Method.Name == nameof(ILogger.Error)), Is.EqualTo(1));
        });
    }

    [Test]
    public void Save_ThenLoad_ReturnsTheSavedSettings()
    {
        // Arrange
        var sut = CreateSut();
        var saved = new NavSyncSettings { CompanyFilter = "Carnegie" };

        // Act
        sut.Save(saved);
        var loaded = sut.Load();

        // Assert
        Assert.That(loaded, Is.EqualTo(saved));
    }

    [Test]
    public void Save_WritesCamelCaseJson()
    {
        // Act
        CreateSut().Save(new NavSyncSettings { CompanyFilter = "Carnegie" });

        // Assert
        Assert.That(File.ReadAllText(FilePath), Does.Contain("\"companyFilter\""));
    }
}
