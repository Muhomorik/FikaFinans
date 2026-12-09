using Autofac;
using Azure.Core;
using Azure.Identity;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Settings;
using FikaFinans.Application.Storage.Bank;
using FikaFinans.Infrastructure.Bank.Persistence;
using FikaFinans.Infrastructure.DependencyInjection;
using FikaFinans.Infrastructure.Pipeline.Signals;
using FikaFinans.Infrastructure.Storage.AzureDataTables;
using FikaFinans.Infrastructure.Storage.AzureQueues;
using FikaFinans.Infrastructure.Storage.Sqlite;
using FikaFinans.Infrastructure.YieldRaccoon;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace FikaFinans.Infrastructure.Tests.DependencyInjection;

/// <summary>
/// The SUT is the container built from <see cref="NavSyncModule"/>. The module is a
/// configuration object (three enum picks), so it's built with <c>new</c> per case.
/// </summary>
[TestFixture]
[TestOf(typeof(NavSyncModule))]
public sealed class NavSyncModuleTests
{
    private const string DbPath = @"C:\yr\YieldRaccoon.db";
    private const string BaseUrl = "https://yr.example";

    private IContainer? _container;

    [TearDown]
    public void TearDown() => _container?.Dispose();

    /// <summary>Host prerequisites the module expects, then the module itself.</summary>
    private const string ApiClientId = "00000000-0000-0000-0000-000000000002";

    private readonly Mock<TokenCredential> _credential = new();

    private IContainer Build(
        PipelineStore storage,
        YieldRaccoonSource yieldRaccoon,
        MessageBus bus,
        YieldRaccoonBackendCaller backendCaller = YieldRaccoonBackendCaller.App,
        NavDetectionSource detection = NavDetectionSource.YieldRaccoon,
        Action<ContainerBuilder>? overrides = null)
    {
        var builder = new ContainerBuilder();
        builder.RegisterInstance(new NavSyncOptions { CompanyFilter = "Schroder" });
        builder.RegisterInstance(new YieldRaccoonSettings
        {
            Sqlite = new YieldRaccoonDbSettings { YieldRaccoonDbPath = DbPath },
            Backend = new YieldRaccoonBackendSettings { BaseUrl = BaseUrl, ApiClientId = ApiClientId },
        });
        builder.RegisterInstance(new YieldRaccoonBackendCredential(_credential.Object));
        builder.RegisterInstance(TimeProvider.System);
        builder.RegisterInstance(new Mock<IDbContextFactory<BankDbContext>>().Object);
        builder.RegisterInstance(new AzureTablesOptions { ServiceUri = new Uri("https://storage.example.table.core.windows.net") });
        builder.RegisterInstance(new AzureQueuesOptions { QueueServiceUri = new Uri("https://storage.example.queue.core.windows.net") });
        builder.RegisterModule(new NavSyncModule(storage, yieldRaccoon, bus, backendCaller, detection));
        overrides?.Invoke(builder);
        _container = builder.Build();
        return _container;
    }

    [Test]
    public void Load_WpfSources_ResolvesSqliteAndRx()
    {
        // Arrange
        var container = Build(PipelineStore.Sqlite, YieldRaccoonSource.Sqlite, MessageBus.Rx);

        // Act & Assert
        Assert.Multiple(() =>
        {
            Assert.That(container.Resolve<ILatestNavProvider>(), Is.InstanceOf<YieldRaccoonSqliteNavProvider>());
            Assert.That(container.Resolve<IIsinProgressRepository>(), Is.InstanceOf<SqliteIsinProgressRepository>());
            Assert.That(container.Resolve<INavSignalPublisher>(), Is.InstanceOf<LocalRxNavSignalBus>());
        });
    }

    [Test]
    public void Load_FunctionAppSources_ResolvesAzureTypes()
    {
        // Arrange
        var container = Build(PipelineStore.AzureDataTables, YieldRaccoonSource.Backend, MessageBus.QueueStorage);

        // Act & Assert
        Assert.Multiple(() =>
        {
            Assert.That(container.Resolve<ILatestNavProvider>(), Is.InstanceOf<YieldRaccoonBackendNavProvider>());
            Assert.That(container.Resolve<IIsinProgressRepository>(), Is.InstanceOf<AzureDataTablesIsinProgressRepository>());
            Assert.That(container.Resolve<INavSignalPublisher>(), Is.InstanceOf<QueueStorageNavSignalPublisher>());
        });
    }

    [Test]
    public void Load_MixedSources_PicksEachSeamIndependently()
    {
        // Arrange
        var container = Build(PipelineStore.Sqlite, YieldRaccoonSource.Backend, MessageBus.Rx);

        // Act & Assert
        Assert.Multiple(() =>
        {
            Assert.That(container.Resolve<ILatestNavProvider>(), Is.InstanceOf<YieldRaccoonBackendNavProvider>());
            Assert.That(container.Resolve<IIsinProgressRepository>(), Is.InstanceOf<SqliteIsinProgressRepository>());
            Assert.That(container.Resolve<INavSignalPublisher>(), Is.InstanceOf<LocalRxNavSignalBus>());
        });
    }

    [Test]
    public void Load_RxBus_PublisherAndSourceAreSameInstance()
    {
        // Arrange
        var container = Build(PipelineStore.Sqlite, YieldRaccoonSource.Sqlite, MessageBus.Rx);

        // Act
        var publisher = container.Resolve<INavSignalPublisher>();
        var source = container.Resolve<INavSignalSource>();

        // Assert — one stream, so the detector's publish reaches the local host.
        Assert.That(source, Is.SameAs(publisher));
    }

    [Test]
    public void Load_SelectedService_IsSingleInstance()
    {
        // Arrange
        var container = Build(PipelineStore.AzureDataTables, YieldRaccoonSource.Backend, MessageBus.QueueStorage);

        // Act
        var first = container.Resolve<ILatestNavProvider>();
        var second = container.Resolve<ILatestNavProvider>();

        // Assert
        Assert.That(second, Is.SameAs(first));
    }

    [Test]
    public void Load_AnySources_BuildsDbOptionsFromSqliteSection()
    {
        // Arrange
        var container = Build(PipelineStore.Sqlite, YieldRaccoonSource.Sqlite, MessageBus.Rx);

        // Act
        var options = container.Resolve<YieldRaccoonDbOptions>();

        // Assert
        Assert.That(options.YieldRaccoonDbPath, Is.EqualTo(DbPath));
    }

    [Test]
    public void Load_AnySources_BuildsBackendOptionsFromBackendSection()
    {
        // Arrange
        var container = Build(PipelineStore.AzureDataTables, YieldRaccoonSource.Backend, MessageBus.QueueStorage);

        // Act
        var options = container.Resolve<YieldRaccoonBackendOptions>();

        // Assert
        Assert.That(options.BaseUrl, Is.EqualTo(BaseUrl));
    }

    [Test]
    public async Task Load_BackendSource_ProviderSendsTokenFromHostCredential()
    {
        // Arrange — the host's credential stops the call before any network IO, so seeing its
        // exception proves the provider's HttpClient asks it for a token for our scope.
        var stop = new CredentialUnavailableException("stop before the network");
        _credential
            .Setup(x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(stop);
        var container = Build(PipelineStore.AzureDataTables, YieldRaccoonSource.Backend, MessageBus.QueueStorage);
        var provider = container.Resolve<ILatestNavProvider>();

        // Act & Assert
        var ex = await Assert.ThrowsAsync<CredentialUnavailableException>(() => provider.GetLatestNavDatesAsync());
        Assert.Multiple(() =>
        {
            Assert.That(ex, Is.SameAs(stop));
            _credential.Verify(
                x => x.GetTokenAsync(
                    It.Is<TokenRequestContext>(c => c.Scopes.SequenceEqual(new[] { $"api://{ApiClientId}/.default" })),
                    It.IsAny<CancellationToken>()),
                Times.Once);
        });
    }

    [TestCase(YieldRaccoonBackendCaller.User, "/Funds.Read.Delegated")]
    [TestCase(YieldRaccoonBackendCaller.App, "/.default")]
    public void Load_BackendCaller_BuildsThatCallersScope(YieldRaccoonBackendCaller caller, string scopeSuffix)
    {
        // Arrange
        var container = Build(PipelineStore.Sqlite, YieldRaccoonSource.Backend, MessageBus.Rx, caller);

        // Act
        var options = container.Resolve<YieldRaccoonBackendOptions>();

        // Assert
        Assert.That(options.Scope, Is.EqualTo($"api://{ApiClientId}{scopeSuffix}"));
    }

    [TestCase(YieldRaccoonSource.Sqlite, DbPath)]
    [TestCase(YieldRaccoonSource.Backend, BaseUrl)]
    public void Load_SelectedSource_DescribesThatSource(YieldRaccoonSource yieldRaccoon, string location)
    {
        // Arrange
        var container = Build(PipelineStore.Sqlite, yieldRaccoon, MessageBus.Rx);

        // Act
        var info = container.Resolve<NavSourceInfo>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(info.Location, Is.EqualTo(location));
            Assert.That(info.IsConfigured, Is.True);
        });
    }

    [TestCase(PipelineStore.Sqlite, YieldRaccoonSource.Sqlite, MessageBus.Rx)]
    [TestCase(PipelineStore.AzureDataTables, YieldRaccoonSource.Backend, MessageBus.QueueStorage)]
    public void Load_AnySources_ResolvesSharedUseCases(PipelineStore storage, YieldRaccoonSource yieldRaccoon, MessageBus bus)
    {
        // Arrange
        var container = Build(storage, yieldRaccoon, bus);

        // Act & Assert
        Assert.Multiple(() =>
        {
            Assert.That(container.Resolve<INavChangeDetector>(), Is.InstanceOf<NavChangeDetector>());
            Assert.That(container.Resolve<INavSyncOverviewQuery>(), Is.InstanceOf<NavSyncOverviewQuery>());
        });
    }

    /// <summary>
    /// Stand-ins for YR, the snapshot and the progress table, registered after the module so
    /// they replace the real ones: the tests below see which source the use cases call.
    /// </summary>
    private sealed class Sources
    {
        public Mock<ILatestNavProvider> YieldRaccoon { get; } = new();
        public Mock<INavSyncSnapshotStore> Snapshot { get; } = new();
        public Mock<IIsinProgressRepository> Progress { get; } = new();

        public Sources()
        {
            YieldRaccoon.Setup(x => x.GetLatestNavDatesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
            Snapshot.Setup(x => x.GetLatestNavDatesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
            Snapshot.Setup(x => x.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(NavSyncSnapshot.Empty);
            Progress
                .Setup(x => x.QueryPartitionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync([]);
        }

        public void Register(ContainerBuilder builder)
        {
            builder.RegisterInstance(YieldRaccoon.Object).As<ILatestNavProvider>();
            builder.RegisterInstance(Snapshot.Object).As<INavSyncSnapshotStore>();
            builder.RegisterInstance(Progress.Object).As<IIsinProgressRepository>();
        }
    }

    [Test]
    public void Load_AzureDataTablesStore_ResolvesTheAzureSnapshotStore()
    {
        // Arrange
        var container = Build(PipelineStore.AzureDataTables, YieldRaccoonSource.Backend, MessageBus.QueueStorage);

        // Act & Assert
        Assert.That(container.Resolve<INavSyncSnapshotStore>(), Is.InstanceOf<AzureDataTablesNavSyncSnapshotStore>());
    }

    [Test]
    public async Task Load_SnapshotDetection_DetectorReadsTheSnapshotNotYieldRaccoon()
    {
        // Arrange
        var sources = new Sources();
        var container = Build(
            PipelineStore.AzureDataTables, YieldRaccoonSource.Backend, MessageBus.QueueStorage,
            detection: NavDetectionSource.NavSyncSnapshot, overrides: sources.Register);

        // Act
        await container.Resolve<INavChangeDetector>().DescribeAsync();

        // Assert
        sources.Snapshot.Verify(x => x.GetLatestNavDatesAsync(It.IsAny<CancellationToken>()), Times.Once);
        sources.YieldRaccoon.Verify(x => x.GetLatestNavDatesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Load_YieldRaccoonDetection_DetectorReadsTheSelectedSource()
    {
        // Arrange
        var sources = new Sources();
        var container = Build(
            PipelineStore.Sqlite, YieldRaccoonSource.Sqlite, MessageBus.Rx,
            detection: NavDetectionSource.YieldRaccoon, overrides: sources.Register);

        // Act
        await container.Resolve<INavChangeDetector>().DescribeAsync();

        // Assert
        sources.YieldRaccoon.Verify(x => x.GetLatestNavDatesAsync(It.IsAny<CancellationToken>()), Times.Once);
        sources.Snapshot.Verify(x => x.GetLatestNavDatesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Load_SnapshotDetection_RunnerReadsYieldRaccoonAndSavesTheSnapshot()
    {
        // Arrange
        var sources = new Sources();
        var fund = new FundNavInfo("LU0000000001", new DateTimeOffset(2026, 6, 5, 0, 0, 0, TimeSpan.Zero), "Schroder");
        sources.YieldRaccoon.Setup(x => x.GetLatestNavDatesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([fund]);
        var container = Build(
            PipelineStore.AzureDataTables, YieldRaccoonSource.Backend, MessageBus.QueueStorage,
            detection: NavDetectionSource.NavSyncSnapshot, overrides: sources.Register);

        // Act
        await container.Resolve<INavCheckRunner>().RunAsync();

        // Assert — YR is read once, by the runner; the detector then reads the snapshot.
        sources.YieldRaccoon.Verify(x => x.GetLatestNavDatesAsync(It.IsAny<CancellationToken>()), Times.Once);
        sources.Snapshot.Verify(
            x => x.SaveAsync(
                It.Is<IReadOnlyList<FundNavInfo>>(f => f.SequenceEqual(new[] { fund })),
                It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()),
            Times.Once);
        sources.Snapshot.Verify(x => x.GetLatestNavDatesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Load_SnapshotDetection_OverviewCarriesTheSnapshotsCheckTime()
    {
        // Arrange
        var sources = new Sources();
        var checkedAt = new DateTimeOffset(2026, 12, 7, 6, 30, 0, TimeSpan.Zero);
        sources.Snapshot
            .Setup(x => x.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NavSyncSnapshot(checkedAt, []));
        var container = Build(
            PipelineStore.AzureDataTables, YieldRaccoonSource.Backend, MessageBus.QueueStorage,
            detection: NavDetectionSource.NavSyncSnapshot, overrides: sources.Register);

        // Act
        var overview = await container.Resolve<INavSyncOverviewQuery>().GetAsync();

        // Assert
        Assert.That(overview.NavCheckedAt, Is.EqualTo(checkedAt));
    }

    [Test]
    public async Task Load_YieldRaccoonDetection_OverviewIsCheckedNowAndNeverAsksTheSnapshot()
    {
        // Arrange
        var sources = new Sources();
        var container = Build(
            PipelineStore.Sqlite, YieldRaccoonSource.Sqlite, MessageBus.Rx,
            detection: NavDetectionSource.YieldRaccoon, overrides: sources.Register);
        var before = DateTimeOffset.UtcNow;

        // Act
        var overview = await container.Resolve<INavSyncOverviewQuery>().GetAsync();

        // Assert — a live read: YR was checked just now.
        Assert.That(overview.NavCheckedAt, Is.GreaterThanOrEqualTo(before));
        sources.Snapshot.Verify(x => x.GetAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
