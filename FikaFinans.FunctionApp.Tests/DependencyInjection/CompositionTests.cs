using Autofac;
using Autofac.Extensions.DependencyInjection;

using Azure.Identity;

using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Storage.Bank;
using FikaFinans.FunctionApp.Api;
using FikaFinans.FunctionApp.Dtos.Application;
using FikaFinans.Infrastructure.Pipeline.Signals;
using FikaFinans.Infrastructure.Storage.AzureQueues;
using FikaFinans.Infrastructure.Storage.AzureDataTables;
using FikaFinans.Infrastructure.YieldRaccoon;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Moq;

namespace FikaFinans.FunctionApp.Tests.DependencyInjection;

/// <summary>
/// The real Function App container: the host's services (logging, clock) populated into
/// Autofac, then <see cref="Program.RegisterServices"/> — the same call the host makes.
/// Function classes are activated the way the worker does it, via <see cref="ActivatorUtilities"/>.
/// </summary>
[TestFixture]
[TestOf(typeof(Program))]
public sealed class CompositionTests
{
    private AutofacServiceProvider _provider = null!;

    private const string TableServiceUri = "https://storage.example.table.core.windows.net";
    private const string QueueServiceUri = "https://storage.example.queue.core.windows.net";

    // Env vars like NavSync__CompanyFilter arrive in IConfiguration as NavSync:CompanyFilter.
    [SetUp]
    public void SetUp() => _provider = Build(new Dictionary<string, string?>
    {
        ["NavSync:CompanyFilter"] = "Schroder",
        ["AzureTables:ServiceUri"] = TableServiceUri,
        ["PipelineQueues:queueServiceUri"] = QueueServiceUri,
    });

    [TearDown]
    public void TearDown() => _provider.Dispose();

    /// <summary>
    /// The container the host builds, from the given app settings. <paramref name="overrides"/>
    /// registers after the host, so it replaces a service — for tests that must not reach Azure.
    /// </summary>
    private static AutofacServiceProvider Build(
        Dictionary<string, string?> settings, Action<ContainerBuilder>? overrides = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);

        var builder = new ContainerBuilder();
        builder.Populate(services);
        Program.RegisterServices(builder, configuration);
        overrides?.Invoke(builder);

        return new AutofacServiceProvider(builder.Build());
    }

    /// <summary>Swaps the SetUp container for one built from <paramref name="settings"/>.</summary>
    private void Rebuild(Dictionary<string, string?> settings)
    {
        _provider.Dispose();
        _provider = Build(settings);
    }

    [Test]
    public void RegisterServices_FunctionAppSources_ResolveAzureTypes()
    {
        // Act & Assert
        Assert.Multiple(() =>
        {
            Assert.That(_provider.GetRequiredService<ILatestNavProvider>(), Is.InstanceOf<YieldRaccoonBackendNavProvider>());
            Assert.That(_provider.GetRequiredService<IIsinProgressRepository>(), Is.InstanceOf<AzureDataTablesIsinProgressRepository>());
            Assert.That(_provider.GetRequiredService<INavSignalPublisher>(), Is.InstanceOf<QueueStorageNavSignalPublisher>());
            Assert.That(_provider.GetRequiredService<INavSyncSnapshotStore>(), Is.InstanceOf<AzureDataTablesNavSyncSnapshotStore>());
            Assert.That(_provider.GetRequiredService<INavCheckRunner>(), Is.Not.Null);
        });
    }

    [Test]
    public void RegisterServices_YieldRaccoonBackend_SignsInWithDefaultAzureCredential()
    {
        // Act — managed identity in Azure, `az login` locally; constructing it calls nothing.
        var credential = _provider.GetRequiredService<YieldRaccoonBackendCredential>();

        // Assert
        Assert.That(credential.Credential, Is.InstanceOf<DefaultAzureCredential>());
    }

    [Test]
    public void RegisterServices_AzureTablesSection_BindsServiceUri()
    {
        // Act
        var options = _provider.GetRequiredService<AzureTablesOptions>();

        // Assert
        Assert.That(options.ServiceUri, Is.EqualTo(new Uri(TableServiceUri)));
    }

    [Test]
    public void RegisterServices_NoAzureTablesServiceUri_RepositoryFailsNamingTheSetting()
    {
        // Arrange
        Rebuild([]);

        // Act
        var ex = Assert.Catch(() => _provider.GetRequiredService<IIsinProgressRepository>());

        // Assert — Autofac wraps the cause; the setting's name must reach whoever reads the log.
        Assert.That(ex!.ToString(), Does.Contain("AzureTables__ServiceUri"));
    }

    [Test]
    public void RegisterServices_PipelineQueuesSection_BindsQueueServiceUri()
    {
        // Act — the same setting the Step 1 queue trigger will use as its keyless connection.
        var options = _provider.GetRequiredService<AzureQueuesOptions>();

        // Assert
        Assert.That(options.QueueServiceUri, Is.EqualTo(new Uri(QueueServiceUri)));
    }

    [Test]
    public void RegisterServices_NoQueueServiceUri_PublisherFailsNamingTheSetting()
    {
        // Arrange
        Rebuild([]);

        // Act
        var ex = Assert.Catch(() => _provider.GetRequiredService<INavSignalPublisher>());

        // Assert
        Assert.That(ex!.ToString(), Does.Contain("PipelineQueues__queueServiceUri"));
    }

    [Test]
    public void RegisterServices_NavSyncSection_BindsOptions()
    {
        // Arrange
        Rebuild(new Dictionary<string, string?> { ["NavSync:CompanyFilter"] = "Carnegie" });

        // Act
        var options = _provider.GetRequiredService<NavSyncOptions>();

        // Assert
        Assert.That(options.CompanyFilter, Is.EqualTo("Carnegie"));
    }

    [Test]
    public void RegisterServices_NoNavSyncSection_CompanyFilterIsSchroder()
    {
        // Arrange
        Rebuild([]);

        // Act
        var options = _provider.GetRequiredService<NavSyncOptions>();

        // Assert
        Assert.That(options.CompanyFilter, Is.EqualTo("Schroder"));
    }

    [Test]
    public void RegisterServices_CompanyFilterExplicitlyEmpty_KeepsEmptyForAllCompanies()
    {
        // Arrange
        Rebuild(new Dictionary<string, string?> { ["NavSync:CompanyFilter"] = "" });

        // Act
        var options = _provider.GetRequiredService<NavSyncOptions>();

        // Assert
        Assert.That(options.CompanyFilter, Is.Empty);
    }

    [Test]
    public void RegisterServices_YieldRaccoonBackendSection_ReachesBackendOptions()
    {
        // Arrange
        Rebuild(new Dictionary<string, string?>
        {
            ["YieldRaccoon:Backend:BaseUrl"] = "https://yr.example",
            ["YieldRaccoon:Backend:ApiClientId"] = "00000000-0000-0000-0000-000000000002",
        });

        // Act
        var options = _provider.GetRequiredService<YieldRaccoonBackendOptions>();
        var source = _provider.GetRequiredService<NavSourceInfo>();

        // Assert — the Function App calls as itself (managed identity): app-only .default scope.
        Assert.Multiple(() =>
        {
            Assert.That(options.BaseUrl, Is.EqualTo("https://yr.example"));
            Assert.That(options.Scope, Is.EqualTo("api://00000000-0000-0000-0000-000000000002/.default"));
            Assert.That(source.IsConfigured, Is.True);
        });
    }

    [Test]
    public void RegisterServices_NoYieldRaccoonSection_BackendIsNotConfigured()
    {
        // Arrange
        Rebuild([]);

        // Act
        var options = _provider.GetRequiredService<YieldRaccoonBackendOptions>();
        var source = _provider.GetRequiredService<NavSourceInfo>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(options.BaseUrl, Is.Empty);
            Assert.That(source.IsConfigured, Is.False);
        });
    }

    [Test]
    public void RegisterServices_NavSyncApi_IsActivatedLikeTheWorkerDoes()
    {
        // Act
        var api = ActivatorUtilities.CreateInstance<NavSyncApi>(_provider);

        // Assert
        Assert.That(api, Is.Not.Null);
    }

    /// <summary>
    /// The container with stand-ins for YR, the snapshot and the progress table, so the API runs
    /// without reaching Azure and the test sees which source it read.
    /// </summary>
    private (Mock<ILatestNavProvider> YieldRaccoon, Mock<INavSyncSnapshotStore> Snapshot) BuildWithStandIns()
    {
        var yieldRaccoon = new Mock<ILatestNavProvider>();
        yieldRaccoon.Setup(x => x.GetLatestNavDatesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var snapshot = new Mock<INavSyncSnapshotStore>();
        snapshot.Setup(x => x.GetLatestNavDatesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        snapshot.Setup(x => x.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(NavSyncSnapshot.Empty);
        var emptyStore = new Mock<IIsinProgressRepository>();
        emptyStore
            .Setup(x => x.QueryPartitionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        _provider.Dispose();
        _provider = Build(
            new Dictionary<string, string?>
            {
                ["NavSync:CompanyFilter"] = "Schroder",
                ["PipelineQueues:queueServiceUri"] = QueueServiceUri,
            },
            b =>
            {
                b.RegisterInstance(yieldRaccoon.Object).As<ILatestNavProvider>();
                b.RegisterInstance(snapshot.Object).As<INavSyncSnapshotStore>();
                b.RegisterInstance(emptyStore.Object).As<IIsinProgressRepository>();
            });
        return (yieldRaccoon, snapshot);
    }

    [Test]
    public async Task RegisterServices_NavSyncApi_EmptySnapshot_ServesEmptyOverview()
    {
        // Arrange
        BuildWithStandIns();
        var api = ActivatorUtilities.CreateInstance<NavSyncApi>(_provider);

        // Act
        var result = await api.GetOverview(new DefaultHttpContext().Request, CancellationToken.None);

        // Assert — no check has saved a snapshot yet: no funds, and the API still answers.
        Assert.That(result, Is.InstanceOf<OkObjectResult>());
        var dto = (NavSyncOverviewDto)((OkObjectResult)result).Value!;
        Assert.Multiple(() =>
        {
            Assert.That(dto.Company, Is.EqualTo("Schroder"));
            Assert.That(dto.Funds, Is.Empty);
            Assert.That(dto.Counts.Total, Is.Zero);
            Assert.That(dto.NavCheckedAt, Is.Null);
        });
    }

    [Test]
    public async Task RegisterServices_NavSyncApi_ReadsTheSnapshotNeverYieldRaccoon()
    {
        // Arrange — YR sleeps on F1 (~60 s to wake); only the NAV check timer may call it.
        var (yieldRaccoon, snapshot) = BuildWithStandIns();
        var api = ActivatorUtilities.CreateInstance<NavSyncApi>(_provider);

        // Act
        await api.GetOverview(new DefaultHttpContext().Request, CancellationToken.None);

        // Assert
        snapshot.Verify(x => x.GetLatestNavDatesAsync(It.IsAny<CancellationToken>()), Times.Once);
        yieldRaccoon.Verify(x => x.GetLatestNavDatesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
