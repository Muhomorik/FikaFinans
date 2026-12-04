using FikaFinans.Application.Settings;
using FikaFinans.Infrastructure.DependencyInjection;

namespace FikaFinans.Infrastructure.Tests.DependencyInjection;

[TestFixture]
[TestOf(typeof(YieldRaccoonSourceConfig))]
public sealed class YieldRaccoonSourceConfigTests
{
    private const string DbPath = @"C:\yr\YieldRaccoon.db";
    private const string BaseUrl = "https://yr.example";

    private static YieldRaccoonSettings Settings(string dbPath = "", string baseUrl = "") => new()
    {
        Sqlite = new YieldRaccoonDbSettings { YieldRaccoonDbPath = dbPath },
        Backend = new YieldRaccoonBackendSettings { BaseUrl = baseUrl },
    };

    [Test]
    public void Describe_SqliteWithPath_IsConfiguredAtThatPath()
    {
        // Act
        var info = YieldRaccoonSourceConfig.Describe(YieldRaccoonSource.Sqlite, Settings(dbPath: DbPath));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(info.IsConfigured, Is.True);
            Assert.That(info.Location, Is.EqualTo(DbPath));
            Assert.That(info.Name, Is.Not.Empty);
        });
    }

    [Test]
    public void Describe_SqliteWithoutPath_IsNotConfigured()
    {
        // Act — the backend's URL belongs to another source and must not count.
        var info = YieldRaccoonSourceConfig.Describe(YieldRaccoonSource.Sqlite, Settings(baseUrl: BaseUrl));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(info.IsConfigured, Is.False);
            Assert.That(info.Location, Is.Empty);
        });
    }

    [Test]
    public void Describe_BackendWithUrl_IsConfiguredAtThatUrl()
    {
        // Act
        var info = YieldRaccoonSourceConfig.Describe(YieldRaccoonSource.Backend, Settings(baseUrl: BaseUrl));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(info.IsConfigured, Is.True);
            Assert.That(info.Location, Is.EqualTo(BaseUrl));
            Assert.That(info.Name, Is.Not.Empty);
        });
    }

    [Test]
    public void Describe_BackendWithoutUrl_IsNotConfigured()
    {
        // Act — the SQLite path belongs to another source and must not count.
        var info = YieldRaccoonSourceConfig.Describe(YieldRaccoonSource.Backend, Settings(dbPath: DbPath));

        // Assert
        Assert.That(info.IsConfigured, Is.False);
    }

    [Test]
    public void Describe_EachSource_HasItsOwnName()
    {
        // Act
        var sqlite = YieldRaccoonSourceConfig.Describe(YieldRaccoonSource.Sqlite, Settings());
        var backend = YieldRaccoonSourceConfig.Describe(YieldRaccoonSource.Backend, Settings());

        // Assert
        Assert.That(sqlite.Name, Is.Not.EqualTo(backend.Name));
    }
}
