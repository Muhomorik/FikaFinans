using Autofac;
using Azure.Data.Tables;
using Azure.Identity;
using Azure.Storage.Queues;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Settings;
using FikaFinans.Application.Storage.Bank;
using FikaFinans.Infrastructure.Pipeline.Signals;
using FikaFinans.Infrastructure.Storage.AzureDataTables;
using FikaFinans.Infrastructure.Storage.AzureQueues;
using FikaFinans.Infrastructure.Storage.Sqlite;
using FikaFinans.Infrastructure.YieldRaccoon;
using NLog;

namespace FikaFinans.Infrastructure.DependencyInjection;

/// <summary>
/// NAV Sync wiring shared by WPF and the Function App. Each seam has one keyed
/// implementation per backend; the host's enums pick which one is resolved.
/// </summary>
/// <remarks>
/// The host registers <see cref="NavSyncOptions"/> (the company filter),
/// <see cref="YieldRaccoonSettings"/> (one section per source) and <see cref="TimeProvider"/>; with
/// <see cref="PipelineStore.Sqlite"/> it also registers the bank <c>IDbContextFactory</c>, and
/// with <see cref="PipelineStore.AzureDataTables"/> the <see cref="AzureTablesOptions"/>; with
/// <see cref="MessageBus.QueueStorage"/> the <see cref="AzureQueuesOptions"/>; with
/// <see cref="YieldRaccoonSource.Backend"/> the <see cref="YieldRaccoonBackendCredential"/>.
/// Only the chosen keys are ever resolved, so the other backends' dependencies may be missing.
/// <para>
/// <see cref="ILatestNavProvider"/> is always YieldRaccoon itself, per <see cref="YieldRaccoonSource"/>.
/// The detector reads what <see cref="NavDetectionSource"/> picks: YR, or the saved snapshot.
/// <see cref="NavCheckRunner"/> needs a snapshot store, so only a host with one (Azure Data
/// Tables) resolves it.
/// </para>
/// </remarks>
public sealed class NavSyncModule(
    PipelineStore storage,
    YieldRaccoonSource yieldRaccoon,
    MessageBus messageBus,
    YieldRaccoonBackendCaller backendCaller,
    NavDetectionSource detection)
    : Autofac.Module
{
    protected override void Load(ContainerBuilder builder)
    {
        RegisterYieldRaccoonSources(builder);
        RegisterPipelineStores(builder);
        RegisterMessageBuses(builder);
        RegisterUseCases(builder);
    }

    private void RegisterYieldRaccoonSources(ContainerBuilder builder)
    {
        // Each source's options come from its own section of the host's YieldRaccoonSettings.
        builder.Register(ctx => YieldRaccoonSourceConfig.DbOptions(ctx.Resolve<YieldRaccoonSettings>()))
            .As<YieldRaccoonDbOptions>()
            .SingleInstance();
        builder.Register(ctx => YieldRaccoonSourceConfig.BackendOptions(ctx.Resolve<YieldRaccoonSettings>(), backendCaller))
            .As<YieldRaccoonBackendOptions>()
            .SingleInstance();
        builder.Register(ctx => YieldRaccoonSourceConfig.Describe(yieldRaccoon, ctx.Resolve<YieldRaccoonSettings>()))
            .As<NavSourceInfo>()
            .SingleInstance();

        builder.Register(ctx => new YieldRaccoonSqliteNavProvider(
                LogManager.GetLogger(nameof(YieldRaccoonSqliteNavProvider)),
                ctx.Resolve<YieldRaccoonDbOptions>()))
            .Keyed<ILatestNavProvider>(YieldRaccoonSource.Sqlite)
            .SingleInstance();

        builder.Register(BuildBackendNavProvider)
            .Keyed<ILatestNavProvider>(YieldRaccoonSource.Backend)
            .SingleInstance();

        builder.RegisterSelected<ILatestNavProvider, YieldRaccoonSource>(yieldRaccoon);
    }

    private void RegisterPipelineStores(ContainerBuilder builder)
    {
        builder.RegisterType<SqliteIsinProgressRepository>()
            .Keyed<IIsinProgressRepository>(PipelineStore.Sqlite)
            .SingleInstance();

        builder.Register(ctx => new AzureDataTablesIsinProgressRepository(
                CreateTableClient(ctx.Resolve<AzureTablesOptions>(), AzureDataTablesIsinProgressRepository.TableName),
                LogManager.GetLogger(nameof(AzureDataTablesIsinProgressRepository))))
            .Keyed<IIsinProgressRepository>(PipelineStore.AzureDataTables)
            .SingleInstance();

        builder.RegisterSelected<IIsinProgressRepository, PipelineStore>(storage);

        // Azure only: WPF reads YR directly and keeps no snapshot, so it never resolves this.
        builder.Register(ctx => new AzureDataTablesNavSyncSnapshotStore(
                CreateTableClient(ctx.Resolve<AzureTablesOptions>(), AzureDataTablesNavSyncSnapshotStore.TableName),
                LogManager.GetLogger(nameof(AzureDataTablesNavSyncSnapshotStore))))
            .Keyed<INavSyncSnapshotStore>(PipelineStore.AzureDataTables)
            .SingleInstance();

        builder.RegisterSelected<INavSyncSnapshotStore, PipelineStore>(storage);
    }

    // One HttpClient for the provider's lifetime (it's a singleton). The token handler sits in
    // front of the network and asks the host's credential for a token on every request.
    private static YieldRaccoonBackendNavProvider BuildBackendNavProvider(IComponentContext ctx)
    {
        var options = ctx.Resolve<YieldRaccoonBackendOptions>();
        var tokens = new BearerTokenHandler(ctx.Resolve<YieldRaccoonBackendCredential>().Credential, options)
        {
            InnerHandler = new HttpClientHandler(),
        };
        return new YieldRaccoonBackendNavProvider(
            LogManager.GetLogger(nameof(YieldRaccoonBackendNavProvider)),
            options,
            new HttpClient(tokens));
    }

    // Keyless: managed identity in Azure, `az login` locally — no key or connection string anywhere.
    // Fails at resolve, not at startup, so a host that never picks Azure Tables needs no setting.
    private static TableClient CreateTableClient(AzureTablesOptions options, string tableName)
    {
        var serviceUri = options.ServiceUri ?? throw new InvalidOperationException(
            "Azure Tables endpoint is not set — add App Setting AzureTables__ServiceUri " +
            "(https://<account>.table.core.windows.net).");

        return new TableClient(serviceUri, tableName, new DefaultAzureCredential());
    }

    // Keyless like the tables. Default encoding (none): the publisher Base64-encodes itself,
    // so a second encoding here would make the trigger read Base64 text instead of JSON.
    private static QueueClient CreateQueueClient(AzureQueuesOptions options, string queueName)
    {
        var serviceUri = options.QueueServiceUri ?? throw new InvalidOperationException(
            "Azure Queues endpoint is not set — add App Setting PipelineQueues__queueServiceUri " +
            "(https://<account>.queue.core.windows.net).");

        return new QueueServiceClient(serviceUri, new DefaultAzureCredential()).GetQueueClient(queueName);
    }

    private void RegisterMessageBuses(ContainerBuilder builder)
    {
        // One bus instance, two seams (publisher + source) — so the detector's publish
        // reaches the local host's subscription. SingleInstance is essential.
        builder.Register(_ => new LocalRxNavSignalBus(LogManager.GetLogger(nameof(LocalRxNavSignalBus))))
            .AsSelf()
            .SingleInstance();
        builder.Register(ctx => ctx.Resolve<LocalRxNavSignalBus>())
            .Keyed<INavSignalPublisher>(MessageBus.Rx);

        // Local-only seam: in Azure the consumer is the queue trigger, so nothing resolves it there.
        builder.Register(ctx => ctx.Resolve<LocalRxNavSignalBus>())
            .As<INavSignalSource>();

        builder.Register(ctx => new QueueStorageNavSignalPublisher(
                CreateQueueClient(ctx.Resolve<AzureQueuesOptions>(), QueueStorageNavSignalPublisher.QueueName),
                LogManager.GetLogger(nameof(QueueStorageNavSignalPublisher))))
            .Keyed<INavSignalPublisher>(MessageBus.QueueStorage)
            .SingleInstance();

        builder.RegisterSelected<INavSignalPublisher, MessageBus>(messageBus);
    }

    private void RegisterUseCases(ContainerBuilder builder)
    {
        // What detection reads: YR itself, or the snapshot the NAV check timer saved.
        builder.Register(ctx => ctx.Resolve<ILatestNavProvider>())
            .Keyed<ILatestNavProvider>(NavDetectionSource.YieldRaccoon);
        builder.Register(ctx => ctx.Resolve<INavSyncSnapshotStore>())
            .Keyed<ILatestNavProvider>(NavDetectionSource.NavSyncSnapshot);

        builder.Register(ctx => new NavChangeDetector(
                options: ctx.Resolve<NavSyncOptions>(),
                provider: ctx.ResolveKeyed<ILatestNavProvider>(detection),
                isinProgress: ctx.Resolve<IIsinProgressRepository>(),
                publisher: ctx.Resolve<INavSignalPublisher>(),
                logger: LogManager.GetLogger(nameof(NavChangeDetector))))
            .As<INavChangeDetector>()
            .SingleInstance();

        // When YR was read, for the page: now for a live read, the timer's time for the snapshot.
        builder.Register(ctx => new LiveNavCheckTime(ctx.Resolve<TimeProvider>()))
            .Keyed<INavCheckTime>(NavDetectionSource.YieldRaccoon)
            .SingleInstance();
        builder.Register(ctx => new SnapshotNavCheckTime(ctx.Resolve<INavSyncSnapshotStore>()))
            .Keyed<INavCheckTime>(NavDetectionSource.NavSyncSnapshot)
            .SingleInstance();

        builder.Register(ctx => new NavSyncOverviewQuery(
                ctx.Resolve<INavChangeDetector>(),
                ctx.ResolveKeyed<INavCheckTime>(detection),
                ctx.Resolve<NavSyncOptions>(),
                ctx.Resolve<TimeProvider>()))
            .As<INavSyncOverviewQuery>()
            .SingleInstance();

        // The only reader of YR in the Function App: it saves the snapshot everything else reads.
        builder.Register(ctx => new NavCheckRunner(
                yieldRaccoon: ctx.Resolve<ILatestNavProvider>(),
                snapshot: ctx.Resolve<INavSyncSnapshotStore>(),
                detector: ctx.Resolve<INavChangeDetector>(),
                clock: ctx.Resolve<TimeProvider>(),
                logger: LogManager.GetLogger(nameof(NavCheckRunner))))
            .As<INavCheckRunner>()
            .SingleInstance();
    }
}
