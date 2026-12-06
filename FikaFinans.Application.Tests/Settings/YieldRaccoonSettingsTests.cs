using System.Text.Json;
using FikaFinans.Application.Settings;

namespace FikaFinans.Application.Tests.Settings;

[TestFixture]
[TestOf(typeof(YieldRaccoonSettings))]
public sealed class YieldRaccoonSettingsTests
{
    // Mirrors the options the JSON settings stores persist with.
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [Test]
    public void New_NothingSet_EverySourceIsEmpty()
    {
        // Act
        var settings = new YieldRaccoonSettings();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(settings.Sqlite.YieldRaccoonDbPath, Is.Empty);
            Assert.That(settings.Backend.BaseUrl, Is.Empty);
            Assert.That(settings.Backend.TenantId, Is.Empty);
            Assert.That(settings.Backend.ApiClientId, Is.Empty);
            Assert.That(settings.Backend.ClientAppId, Is.Empty);
        });
    }

    [Test]
    public void Deserialize_EmptyObject_EverySourceIsEmpty()
    {
        // Act
        var settings = JsonSerializer.Deserialize<YieldRaccoonSettings>("{}", Options)!;

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(settings.Sqlite.YieldRaccoonDbPath, Is.Empty);
            Assert.That(settings.Backend.BaseUrl, Is.Empty);
            Assert.That(settings.Backend.TenantId, Is.Empty);
            Assert.That(settings.Backend.ApiClientId, Is.Empty);
            Assert.That(settings.Backend.ClientAppId, Is.Empty);
        });
    }

    [Test]
    public void Deserialize_OnlyBackendSet_SqliteSectionStillPresent()
    {
        // Arrange
        const string json = """{ "backend": { "baseUrl": "https://yr.example" } }""";

        // Act
        var settings = JsonSerializer.Deserialize<YieldRaccoonSettings>(json, Options)!;

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(settings.Backend.BaseUrl, Is.EqualTo("https://yr.example"));
            Assert.That(settings.Backend.ApiClientId, Is.Empty);
            Assert.That(settings.Sqlite.YieldRaccoonDbPath, Is.Empty);
        });
    }

    [Test]
    public void Serialize_BothSources_WritesOneCamelCaseSectionPerSource()
    {
        // Arrange
        var original = new YieldRaccoonSettings
        {
            Sqlite = new YieldRaccoonDbSettings { YieldRaccoonDbPath = @"C:\yr\YieldRaccoon.db" },
            Backend = new YieldRaccoonBackendSettings
            {
                BaseUrl = "https://yr.example",
                TenantId = "00000000-0000-0000-0000-000000000001",
                ApiClientId = "00000000-0000-0000-0000-000000000002",
                ClientAppId = "00000000-0000-0000-0000-000000000003",
            },
        };

        // Act
        var json = JsonSerializer.Serialize(original, Options);
        var loaded = JsonSerializer.Deserialize<YieldRaccoonSettings>(json, Options)!;

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(json, Does.Contain("\"sqlite\"").And.Contain("\"yieldRaccoonDbPath\""));
            Assert.That(json, Does.Contain("\"backend\"").And.Contain("\"baseUrl\"")
                .And.Contain("\"tenantId\"").And.Contain("\"apiClientId\"").And.Contain("\"clientAppId\""));
            Assert.That(loaded, Is.EqualTo(original));
        });
    }
}
