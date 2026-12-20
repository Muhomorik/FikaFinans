using System.Text.Json;
using FikaFinans.Application.Settings;

namespace FikaFinans.Application.Tests.Settings;

[TestFixture]
[TestOf(typeof(NavSyncSettings))]
public sealed class NavSyncSettingsTests
{
    // Mirrors the options the JSON settings stores persist with.
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [Test]
    public void Serialize_CompanyFilter_RoundTripsThroughCamelCaseJson()
    {
        // Arrange
        var original = new NavSyncSettings { CompanyFilter = "Carnegie" };

        // Act
        var json = JsonSerializer.Serialize(original, Options);
        var loaded = JsonSerializer.Deserialize<NavSyncSettings>(json, Options)!;

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(json, Does.Contain("\"companyFilter\""), "serializes as camelCase");
            Assert.That(json, Does.Not.Contain("yieldRaccoon"), "the filter knows nothing about the data source");
            Assert.That(loaded, Is.EqualTo(original));
        });
    }

    [Test]
    public void New_NothingSet_CompanyFilterIsSchroder()
    {
        // Act
        var settings = new NavSyncSettings();

        // Assert
        Assert.That(settings.CompanyFilter, Is.EqualTo("Schroder"));
    }

    [Test]
    public void Deserialize_CompanyFilterMissing_FallsBackToSchroder()
    {
        // Act
        var settings = JsonSerializer.Deserialize<NavSyncSettings>("{}", Options)!;

        // Assert
        Assert.That(settings.CompanyFilter, Is.EqualTo("Schroder"));
    }

    [Test]
    public void Deserialize_CompanyFilterExplicitlyEmpty_KeepsEmptyForAllCompanies()
    {
        // Act
        var settings = JsonSerializer.Deserialize<NavSyncSettings>("""{ "companyFilter": "" }""", Options)!;

        // Assert
        Assert.That(settings.CompanyFilter, Is.Empty);
    }
}
