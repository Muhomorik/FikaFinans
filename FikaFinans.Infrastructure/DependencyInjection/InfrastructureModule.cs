using System.Reactive.Concurrency;
using Autofac;
using Azure.AI.Projects;
using Azure.Identity;
using FikaFinans.Application.Agents;
using FikaFinans.Application.Bank;
using FikaFinans.Application.Paths;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Agents;
using FikaFinans.Application.Pipeline.Analytics;
using FikaFinans.Application.Pipeline.Configs;
using FikaFinans.Application.Pipeline.Fetch;
using FikaFinans.Application.Pipeline.Llm;
using FikaFinans.Application.Pipeline.Macro;
using FikaFinans.Application.Pipeline.Progress;
using FikaFinans.Application.Pipeline.Run;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Application.Settings;
using FikaFinans.Application.Storage.Bank;
using FikaFinans.Application.UseCases;
using FikaFinans.Application.Schedules;
using FikaFinans.Application.YieldRaccoon;
using FikaFinans.Domain.Models;
using FikaFinans.Infrastructure.Bank;
using FikaFinans.Infrastructure.Bank.Persistence;
using FikaFinans.Infrastructure.Foundry;
using FikaFinans.Infrastructure.Paths;
using FikaFinans.Infrastructure.Pipeline;
using FikaFinans.Infrastructure.Pipeline.Agents;
using FikaFinans.Infrastructure.Pipeline.Analytics;
using FikaFinans.Infrastructure.Pipeline.Configs;
using FikaFinans.Infrastructure.Pipeline.Csv;
using FikaFinans.Infrastructure.Pipeline.Fetch;
using FikaFinans.Infrastructure.Pipeline.Macro;
using FikaFinans.Infrastructure.Pipeline.Progress;
using FikaFinans.Infrastructure.Pipeline.Run;
using FikaFinans.Infrastructure.Pipeline.Signals;
using FikaFinans.Infrastructure.Pipeline.Llm.Foundry;
using FikaFinans.Infrastructure.Prompts;
using FikaFinans.Infrastructure.Schedules;
using FikaFinans.Infrastructure.Settings;
using FikaFinans.Infrastructure.Storage.Sqlite;
using FikaFinans.Infrastructure.YieldRaccoon;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NLog;

namespace FikaFinans.Infrastructure.DependencyInjection;

/// <summary>One required configuration key that wasn't found at startup.</summary>
public sealed record MissingConfiguration(string Key, string Hint);

/// <summary>
/// Autofac module that wires Azure SDK clients, the Foundry file store, one
/// Code-Interpreter fund-analytics agent per deployed model, and the comparison
/// use case. Adding/removing a model is a one-line change in
/// <see cref="FoundryModelIds.ComparisonModels"/> — see <c>Docs/models.md</c>.
/// </summary>
/// <remarks>
/// The Foundry endpoint is read from configuration key <c>FOUNDRY_PROJECT_ENDPOINT</c>
/// (user-secrets locally, App Service config in Azure). Mirrors KanelBrief's setup.
/// When the endpoint is missing the module still registers everything, but the agent
/// clients are pointed at a placeholder URI so DI doesn't crash — the app starts up
/// and the user gets a MessageBox via <see cref="FindMissingConfiguration"/>.
/// </remarks>
/// <param name="storage">Where the pipeline tables (IsinProgress, …) live.</param>
/// <param name="yieldRaccoon">Where YieldRaccoon NAV data is read from.</param>
/// <param name="messageBus">How pipeline signals travel.</param>
public sealed class InfrastructureModule(PipelineStore storage, YieldRaccoonSource yieldRaccoon, MessageBus messageBus)
    : Autofac.Module
{
    public const string FoundryEndpointKey = "FOUNDRY_PROJECT_ENDPOINT";
    private static readonly Uri PlaceholderEndpoint = new("https://foundry-not-configured.invalid/");

    /// <summary>
    /// Inspect <paramref name="config"/> and return any required keys that are missing or blank.
    /// Called from <c>App.OnStartup</c> so the user sees a MessageBox at launch instead of an
    /// opaque crash on first Run click.
    /// </summary>
    public static IReadOnlyList<MissingConfiguration> FindMissingConfiguration(IConfiguration config)
    {
        var missing = new List<MissingConfiguration>();
        if (string.IsNullOrWhiteSpace(config[FoundryEndpointKey]))
        {
            missing.Add(new MissingConfiguration(
                FoundryEndpointKey,
                $"Set via `dotnet user-secrets set {FoundryEndpointKey} https://<your-foundry-project>` in the FikaFinans.Wpf project."));
        }
        return missing;
    }

    /// <summary>
    /// Inspect the persisted AppSettings and return a warning if no model is usable at runtime —
    /// either no deployments exist, the selected model has no matching deployment, or the matched
    /// deployment's name is blank. Returns <c>null</c> when settings are usable.
    /// The runtime falls back to a hardcoded model id so DI never crashes; this check exists to
    /// nudge the user to Settings → Models before the next pipeline run.
    /// </summary>
    public static MissingConfiguration? FindMissingModelConfiguration(AppSettings settings)
    {
        var models = settings.Models;

        if (models.Deployments.Count == 0)
        {
            return new MissingConfiguration(
                "Models.Deployments",
                "No model deployments configured. Open Settings → Models to add at least one.");
        }

        var selected = models.Deployments.FirstOrDefault(d => d.ModelId == models.SelectedModelId);
        if (selected is null)
        {
            return new MissingConfiguration(
                "Models.SelectedModelId",
                $"No deployment matches the selected model '{models.SelectedModelId.Value}'. Open Settings → Models.");
        }

        if (string.IsNullOrWhiteSpace(selected.DeploymentName.Value))
        {
            return new MissingConfiguration(
                $"Models.Deployments[{selected.ModelId.Value}].DeploymentName",
                $"Deployment name for '{selected.ModelId.Value}' is empty. Open Settings → Models.");
        }

        return null;
    }

    protected override void Load(ContainerBuilder builder)
    {
        RegisterSettings(builder);
        RegisterBankServices(builder);
        RegisterFoundryServices(builder);
        RegisterPipelineServices(builder);
        // The desktop app calls the YieldRaccoon backend as the signed-in user.
        builder.RegisterModule(new NavSyncModule(storage, yieldRaccoon, messageBus, YieldRaccoonBackendCaller.User, NavDetectionSource.YieldRaccoon));
    }

    private static void RegisterSettings(ContainerBuilder builder)
    {
        builder.RegisterType<JsonAppSettingsStore>()
            .As<IAppSettingsStore>()
            .SingleInstance();

        // The NAV Sync filter and the YieldRaccoon source config: two unrelated files next to settings.json.
        builder.Register(ctx => new JsonNavSyncSettingsStore(
                LogManager.GetLogger(nameof(JsonNavSyncSettingsStore)),
                SettingsDirectory(ctx)))
            .As<INavSyncSettingsStore>()
            .SingleInstance();

        builder.Register(ctx => new JsonYieldRaccoonSettingsStore(
                LogManager.GetLogger(nameof(JsonYieldRaccoonSettingsStore)),
                SettingsDirectory(ctx)))
            .As<IYieldRaccoonSettingsStore>()
            .SingleInstance();

        builder.RegisterType<WindowsTaskSchedulerWriter>()
            .As<IScheduleWriter>()
            .SingleInstance();
    }

    private static void RegisterBankServices(ContainerBuilder builder)
    {
        // BankDbContext is fronted by a factory — services open a short-lived context
        // per public method via `using var db = _factory.CreateDbContext()`. Singleton
        // DbContext + real SQLite is unsafe under concurrent use; the factory gives us
        // thread-safe context creation while staying cheap.
        builder.Register(ctx =>
            {
                var settings = ctx.Resolve<IAppSettingsStore>().Load();
                var options = BuildBankDbContextOptions(settings.Database);
                return new BankDbContextFactory(options);
            })
            .As<IDbContextFactory<BankDbContext>>()
            .SingleInstance();

        // BankSimulator is SingleInstance so the Bank tab and all bank services share one virtual clock.
        builder.RegisterType<BankSimulator>()
            .AsSelf()
            .SingleInstance();

        builder.RegisterType<LedgerService>()
            .As<ILedgerService>()
            .SingleInstance();

        builder.RegisterType<TradingService>()
            .As<ITradingService>()
            .SingleInstance();

        builder.RegisterType<PortfolioQueryService>()
            .As<IPortfolioQueryService>()
            .SingleInstance();

        builder.Register(ctx => new SendToBankService(
                logger: LogManager.GetLogger(nameof(SendToBankService)),
                trading: ctx.Resolve<ITradingService>(),
                portfolio: ctx.Resolve<IPortfolioQueryService>()))
            .As<ISendToBankService>()
            .SingleInstance();

        builder.RegisterType<SettlementEngine>()
            .As<ISettlementEngine>()
            .SingleInstance();

        builder.RegisterType<BankCsvImporter>()
            .As<IBankCsvImporter>()
            .SingleInstance();

        builder.RegisterType<DataSeeder>()
            .AsSelf()
            .SingleInstance();

        builder.RegisterType<AppStartupInitializer>()
            .AsSelf()
            .SingleInstance();

        RegisterStorageRepositories(builder);
    }

    /// <summary>
    /// Tables-shaped SQLite repositories. Each repo owns its
    /// <see cref="IDbContextFactory{BankDbContext}"/>; they're stateless and
    /// safe as singletons. Phase 5 retired the last EF-direct surfaces in
    /// the bank-sim — every consumer now reaches <c>Fund</c>/<c>NavSnapshot</c>
    /// through <see cref="IFundsRepository"/>.
    /// </summary>
    private static void RegisterStorageRepositories(ContainerBuilder builder)
    {
        builder.RegisterType<SqliteAccountsRepository>()
            .As<IAccountsRepository>()
            .SingleInstance();

        builder.RegisterType<SqliteTradingOrdersRepository>()
            .As<ITradingOrdersRepository>()
            .SingleInstance();

        builder.RegisterType<SqliteTransactionsRepository>()
            .As<ITransactionsRepository>()
            .SingleInstance();

        builder.RegisterType<SqliteJournalEntriesRepository>()
            .As<IJournalEntriesRepository>()
            .SingleInstance();

        builder.RegisterType<SqlitePositionsRepository>()
            .As<IPositionsRepository>()
            .SingleInstance();

        builder.RegisterType<SqliteFundsRepository>()
            .As<IFundsRepository>()
            .SingleInstance();

        builder.RegisterType<SqliteMacroContextRepository>()
            .As<IMacroContextRepository>()
            .SingleInstance();
    }

    private static void RegisterFoundryServices(ContainerBuilder builder)
    {
        builder.RegisterType<EmbeddedPromptProvider>()
            .As<IPromptProvider>()
            .SingleInstance();

        builder.RegisterType<DefaultUserPromptProvider>()
            .As<IDefaultUserPromptProvider>()
            .SingleInstance();

        builder.Register(_ => TimeProvider.System)
            .As<TimeProvider>()
            .SingleInstance();

        builder.Register(BuildFundDataFileSet)
            .AsSelf()
            .SingleInstance();

        builder.Register(BuildAzureCredential)
            .As<Azure.Core.TokenCredential>()
            .SingleInstance();

        builder.Register(BuildAIProjectClient)
            .AsSelf()
            .SingleInstance();

        builder.RegisterType<FoundryFileStore>()
            .As<IFoundryFileStore>()
            .SingleInstance();

        // One IFundAnalyticsAgent per deployed model. Same adapter, only ModelId differs.
        foreach (var modelId in FoundryModelIds.ComparisonModels)
        {
            var captured = modelId; // avoid foreach-variable capture pitfalls
            builder.Register(ctx => new CodeInterpreterFundAnalyticsAgent(
                    logger: LogManager.GetLogger($"{nameof(CodeInterpreterFundAnalyticsAgent)}.{captured}"),
                    projectClient: ctx.Resolve<AIProjectClient>(),
                    fileStore: ctx.Resolve<IFoundryFileStore>(),
                    promptProvider: ctx.Resolve<IPromptProvider>(),
                    fileSet: ctx.Resolve<FundDataFileSet>(),
                    timeProvider: ctx.Resolve<TimeProvider>(),
                    modelId: captured))
                .As<IFundAnalyticsAgent>()
                .SingleInstance();
        }

        builder.RegisterType<CompareModelsUseCase>()
            .AsSelf()
            .SingleInstance();
    }

    private static FundDataFileSet BuildFundDataFileSet(IComponentContext ctx)
    {
        var settings = ctx.Resolve<IAppSettingsStore>().Load();
        return FundDataFileSet.FromFolder(settings.DataFolder);
    }

    private static Azure.Core.TokenCredential BuildAzureCredential(IComponentContext ctx)
    {
        // AzureCliCredential starts an `az` process per token and caches nothing, and the Foundry
        // SDKs (System.ClientModel) don't cache either — so the cache wraps the credential here.
        // With one `az` call an hour, a long process timeout costs nothing and rides out a slow
        // cold start.
        var inner = new DefaultAzureCredential(new DefaultAzureCredentialOptions
        {
            CredentialProcessTimeout = TimeSpan.FromSeconds(60),
        });
        return new CachingTokenCredential(
            inner,
            ctx.Resolve<TimeProvider>(),
            LogManager.GetLogger(typeof(CachingTokenCredential).FullName!));
    }

    private static AIProjectClient BuildAIProjectClient(IComponentContext ctx)
    {
        var endpoint = ResolveFoundryEndpoint(ctx);
        var credential = ctx.Resolve<Azure.Core.TokenCredential>();
        // Reasoning models (gpt-5.x, DeepSeek-R1) running Code Interpreter regularly hold the
        // Responses API socket open past the System.ClientModel default of 100s, then SDK
        // retries swallow the cancellation token. Lift the per-attempt cap so the agent's own
        // RunTimeout governs end-to-end behaviour.
        var options = new AIProjectClientOptions
        {
            NetworkTimeout = TimeSpan.FromMinutes(10),
        };
        return new AIProjectClient(endpoint, credential, options);
    }

    private static Uri ResolveFoundryEndpoint(IComponentContext ctx)
    {
        var config = ctx.Resolve<IConfiguration>();
        var raw = config[FoundryEndpointKey];
        // App.OnStartup already shows a MessageBox listing missing keys via FindMissingConfiguration.
        // Hand the SDK a placeholder so DI graph builds; any actual call surfaces a network error
        // through the per-panel Fail() path instead of crashing startup.
        return string.IsNullOrWhiteSpace(raw) ? PlaceholderEndpoint : new Uri(raw);
    }

    private static void RegisterPipelineServices(ContainerBuilder builder)
    {
        // Paths service — reads AppSettings.Folders at runtime so Settings dialog saves take effect.
        builder.RegisterType<SettingsBackedPathsService>()
            .As<IPathsService>()
            .SingleInstance();

        // Foundry LLM clients used by the hybrid/LLM pipeline steps.
        // All take AIProjectClient (already registered) + the deployment of the model picked in settings.
        // Loggers are named by full type name, so one NLog rule on the namespace covers every client.
        builder.Register(ctx =>
            new FoundryMacroLlmClient(
                LogManager.GetLogger(typeof(FoundryMacroLlmClient).FullName!),
                ctx.Resolve<AIProjectClient>(),
                ResolveDefaultDeploymentName(ctx)))
            .As<IMacroLlmClient>()
            .SingleInstance();

        builder.Register(ctx =>
            new FoundryThemeAdjacencyLlmClient(
                LogManager.GetLogger(typeof(FoundryThemeAdjacencyLlmClient).FullName!),
                ctx.Resolve<AIProjectClient>(),
                ResolveDefaultDeploymentName(ctx)))
            .As<IThemeAdjacencyLlmClient>()
            .SingleInstance();

        builder.Register(ctx =>
            new FoundryFundCatalystLlmClient(
                LogManager.GetLogger(typeof(FoundryFundCatalystLlmClient).FullName!),
                ctx.Resolve<AIProjectClient>(),
                ResolveDefaultDeploymentName(ctx)))
            .As<IFundCatalystLlmClient>()
            .SingleInstance();

        builder.Register(ctx =>
            new FoundryThesisRefinementLlmClient(
                LogManager.GetLogger(typeof(FoundryThesisRefinementLlmClient).FullName!),
                ctx.Resolve<AIProjectClient>(),
                ResolveDefaultDeploymentName(ctx)))
            .As<IThesisRefinementLlmClient>()
            .SingleInstance();

        builder.Register(ctx =>
            new FoundryDifferentiatorLlmClient(
                LogManager.GetLogger(typeof(FoundryDifferentiatorLlmClient).FullName!),
                ctx.Resolve<AIProjectClient>(),
                ResolveDefaultDeploymentName(ctx)))
            .As<IDifferentiatorLlmClient>()
            .SingleInstance();

        // Pipeline agents — simple ones auto-wire via RegisterType; agents with optional
        // constructor params are registered explicitly to avoid Autofac guessing.
        builder.RegisterType<DataLoaderAgent>().As<IDataLoaderAgent>().SingleInstance();
        builder.RegisterType<MetricsCalculatorAgent>().As<IMetricsCalculatorAgent>().SingleInstance();

        builder.Register(ctx => new MacroAnalystAgent(
                // Full type name, so one NLog rule on the agents' namespace covers every agent.
                logger: LogManager.GetLogger(typeof(MacroAnalystAgent).FullName!),
                paths: ctx.Resolve<IPathsService>(),
                llm: ctx.Resolve<IMacroLlmClient>(),
                prompts: ctx.Resolve<IStep03MacroAnalystPromptsProvider>()))
            .As<IMacroAnalystAgent>()
            .SingleInstance();

        builder.RegisterType<SignalScorerAgent>().As<ISignalScorerAgent>().SingleInstance();
        builder.RegisterType<MacroAlignerAgent>().As<IMacroAlignerAgent>().SingleInstance();
        builder.RegisterType<CatalystTaggerAgent>().As<ICatalystTaggerAgent>().SingleInstance();
        builder.RegisterType<ThesisValidatorAgent>().As<IThesisValidatorAgent>().SingleInstance();
        builder.RegisterType<RecommenderAgent>().As<IRecommenderAgent>().SingleInstance();
        // The ctor without a config: RunAsync and the runner use the defaults, the signal-driven
        // step passes its own config per call.
        builder.Register(ctx => new UniverseEnricherAgent(
                logger: LogManager.GetLogger(typeof(UniverseEnricherAgent).FullName!),
                paths: ctx.Resolve<IPathsService>(),
                llm: ctx.Resolve<IDifferentiatorLlmClient>()))
            .As<IUniverseEnricherAgent>()
            .SingleInstance();

        // PortfolioConstructorAgent has two ctors; register explicitly so Autofac
        // uses the (IPathsService) one that defaults to PortfolioConstructorConfig.Default.
        builder.Register(ctx => new PortfolioConstructorAgent(ctx.Resolve<IPathsService>()))
            .As<IPortfolioConstructorAgent>()
            .SingleInstance();

        // JSON / disk seam for the streaming pipeline path. The runner reads
        // boundary outputs (Step 1, Step 3) and writes per-ISIN step outputs
        // (Steps 2, 4, 5, 6, 7, 8) through this gateway during
        // RunAllStreamingAsync.
        builder.RegisterType<StreamingPipelineGateway>()
            .As<IStreamingPipelineGateway>()
            .SingleInstance();

        // StreamingPipelineOptions — built once at composition from
        // AppSettings.Pipeline so per-environment overrides (dev / CI / cloud)
        // share one knob. Re-resolves on each PipelineRunner construction
        // (which is singleton, so once per app lifetime).
        builder.Register(ctx =>
            {
                var settings = ctx.Resolve<IAppSettingsStore>().Load();
                return new StreamingPipelineOptions
                {
                    MaxConcurrentFunds = settings.Pipeline.MaxConcurrentFunds,
                };
            })
            .As<StreamingPipelineOptions>()
            .SingleInstance();

        // The pipeline orchestrator. Today RunAllAsync calls each step
        // universe-wide in sequence; RunAllStreamingAsync runs Steps 1+3
        // universe-wide, fan-outs the per-ISIN block (Steps 2, 4, 5, 6, 7, 8)
        // through Merge(maxConcurrent: StreamingPipelineOptions.MaxConcurrentFunds),
        // then runs Steps 9+10 universe-wide.
        // See Docs/pipeline-step-flow-plan.md for the full design.
        builder.Register(ctx => new PipelineRunner(
                logger: LogManager.GetLogger(nameof(PipelineRunner)),
                dataLoader: ctx.Resolve<IDataLoaderAgent>(),
                metrics: ctx.Resolve<IMetricsCalculatorAgent>(),
                macroAnalyst: ctx.Resolve<IMacroAnalystAgent>(),
                signal: ctx.Resolve<ISignalScorerAgent>(),
                macroAligner: ctx.Resolve<IMacroAlignerAgent>(),
                catalyst: ctx.Resolve<ICatalystTaggerAgent>(),
                thesis: ctx.Resolve<IThesisValidatorAgent>(),
                recommender: ctx.Resolve<IRecommenderAgent>(),
                enricher: ctx.Resolve<IUniverseEnricherAgent>(),
                portfolio: ctx.Resolve<IPortfolioConstructorAgent>(),
                gateway: ctx.Resolve<IStreamingPipelineGateway>(),
                streamingOptions: ctx.Resolve<StreamingPipelineOptions>()))
            .As<IPipelineRunner>()
            .SingleInstance();

        RegisterNavSyncServices(builder);
        RegisterStep01Services(builder);
        RegisterStep02Services(builder);
        RegisterStep03Services(builder);
        RegisterStep04Services(builder);
        RegisterStep05Services(builder);
        RegisterStep06Services(builder);
        RegisterStep07Services(builder);
        RegisterStep08Services(builder);
        RegisterStep09Services(builder);
        RegisterStep10Services(builder);
        RegisterLocalPipelineHost(builder);
    }

    /// <summary>
    /// The redesigned step 2. It shares step 1's progress store and buses, registered there;
    /// only what is step 2's own lands here, so an Azure deployment swaps it the same way.
    /// </summary>
    private static void RegisterStep02Services(ContainerBuilder builder)
    {
        // The JSON file the tab's config editor writes locally; another source in Azure.
        builder.Register(ctx => new JsonBackedStep02MetricsConfigProvider(
                LogManager.GetLogger(nameof(JsonBackedStep02MetricsConfigProvider)),
                ctx.Resolve<IPathsService>()))
            .As<IStep02MetricsConfigProvider>()
            .SingleInstance();

        // Deliberately not SingleInstance, same as step 1's handler: it carries one run's
        // state in fields — record, config, agent output, progress row.
        builder.Register(ctx => new Step02MetricsCalculatorHandler(
                logger: LogManager.GetLogger(nameof(Step02MetricsCalculatorHandler)),
                options: ctx.Resolve<NavSyncOptions>(),
                progress: ctx.Resolve<IIsinProgressStore>(),
                configProvider: ctx.Resolve<IStep02MetricsConfigProvider>(),
                agent: ctx.Resolve<IMetricsCalculatorAgent>(),
                signals: ctx.Resolve<IPipelineSignals>(),
                stepEvents: ctx.Resolve<IStepEventPublisher>()))
            .As<IStep02MetricsCalculator>()
            .InstancePerDependency();

        // Autofac supplies the Func from the registration above, so the entry point mints
        // a fresh handler per signal without knowing a container exists.
        builder.Register(ctx => new Step02MetricsCalculatorEntry(
                LogManager.GetLogger(nameof(Step02MetricsCalculatorEntry)),
                ctx.Resolve<Func<IStep02MetricsCalculator>>()))
            .As<IStep02MetricsCalculatorEntry>()
            .SingleInstance();
    }

    /// <summary>
    /// The redesigned step 3 — only what is step 3's own, as for step 2. It shares step 1's
    /// progress store, buses and metadata provider, registered there.
    /// </summary>
    private static void RegisterStep03Services(ContainerBuilder builder)
    {
        // The three analytics-*.json files locally; KanelBrief in Azure.
        builder.Register(ctx => new FileBackedWeeklyAnalyticsReportsProvider(
                LogManager.GetLogger(nameof(FileBackedWeeklyAnalyticsReportsProvider)),
                ctx.Resolve<IPathsService>()))
            .As<IWeeklyAnalyticsReportsProvider>()
            .SingleInstance();

        // The prompt folder the agent reads today; another source in Azure.
        builder.Register(ctx => new FileBackedStep03MacroAnalystPromptsProvider(
                LogManager.GetLogger(nameof(FileBackedStep03MacroAnalystPromptsProvider)),
                ctx.Resolve<IPathsService>()))
            .As<IStep03MacroAnalystPromptsProvider>()
            .SingleInstance();

        // The week's computed contexts — the app's database locally; the backend's Azure
        // table in cloud.
        builder.Register(ctx => new RepositoryBackedMacroContextStore(
                LogManager.GetLogger(nameof(RepositoryBackedMacroContextStore)),
                ctx.Resolve<IMacroContextRepository>()))
            .As<IMacroContextStore>()
            .SingleInstance();

        // One per process: every handler must share it, or two funds missing together each
        // pay for an LLM call.
        builder.RegisterType<MacroContextSingleFlight>()
            .AsSelf()
            .SingleInstance();

        // Deliberately not SingleInstance, same as steps 1 and 2: it carries one run's
        // state in fields — record, reports, context, progress row.
        builder.Register(ctx => new Step03MacroAnalystHandler(
                logger: LogManager.GetLogger(nameof(Step03MacroAnalystHandler)),
                options: ctx.Resolve<NavSyncOptions>(),
                progress: ctx.Resolve<IIsinProgressStore>(),
                reports: ctx.Resolve<IWeeklyAnalyticsReportsProvider>(),
                contexts: ctx.Resolve<IMacroContextStore>(),
                metadata: ctx.Resolve<IFundMetadataProvider>(),
                promptsProvider: ctx.Resolve<IStep03MacroAnalystPromptsProvider>(),
                agent: ctx.Resolve<IMacroAnalystAgent>(),
                singleFlight: ctx.Resolve<MacroContextSingleFlight>(),
                signals: ctx.Resolve<IPipelineSignals>(),
                stepEvents: ctx.Resolve<IStepEventPublisher>()))
            .As<IStep03MacroAnalyst>()
            .InstancePerDependency();

        // Autofac supplies the Func from the registration above, so the entry point mints
        // a fresh handler per signal without knowing a container exists.
        builder.Register(ctx => new Step03MacroAnalystEntry(
                LogManager.GetLogger(nameof(Step03MacroAnalystEntry)),
                ctx.Resolve<Func<IStep03MacroAnalyst>>()))
            .As<IStep03MacroAnalystEntry>()
            .SingleInstance();
    }

    /// <summary>
    /// The redesigned step 4 — only what is step 4's own, as for steps 2 and 3. It shares
    /// step 1's progress store and buses, registered there.
    /// </summary>
    private static void RegisterStep04Services(ContainerBuilder builder)
    {
        // The JSON file the tab's config editor writes locally; another source in Azure.
        builder.Register(ctx => new JsonBackedStep04SignalsConfigProvider(
                LogManager.GetLogger(nameof(JsonBackedStep04SignalsConfigProvider)),
                ctx.Resolve<IPathsService>()))
            .As<IStep04SignalsConfigProvider>()
            .SingleInstance();

        // Deliberately not SingleInstance, same as steps 1–3: it carries one run's state in
        // fields — record, config, agent output, progress row.
        builder.Register(ctx => new Step04SignalScorerHandler(
                logger: LogManager.GetLogger(nameof(Step04SignalScorerHandler)),
                options: ctx.Resolve<NavSyncOptions>(),
                progress: ctx.Resolve<IIsinProgressStore>(),
                configProvider: ctx.Resolve<IStep04SignalsConfigProvider>(),
                agent: ctx.Resolve<ISignalScorerAgent>(),
                signals: ctx.Resolve<IPipelineSignals>(),
                stepEvents: ctx.Resolve<IStepEventPublisher>()))
            .As<IStep04SignalScorer>()
            .InstancePerDependency();

        // Autofac supplies the Func from the registration above, so the entry point mints
        // a fresh handler per signal without knowing a container exists.
        builder.Register(ctx => new Step04SignalScorerEntry(
                LogManager.GetLogger(nameof(Step04SignalScorerEntry)),
                ctx.Resolve<Func<IStep04SignalScorer>>()))
            .As<IStep04SignalScorerEntry>()
            .SingleInstance();
    }

    /// <summary>
    /// The redesigned step 5 — only what is step 5's own, as for steps 2–4. It has no config
    /// provider: its prompt is a constant in the LLM client. It reads step 3's context store,
    /// registered there, and shares step 1's progress store and buses.
    /// </summary>
    private static void RegisterStep05Services(ContainerBuilder builder)
    {
        // Deliberately not SingleInstance, same as steps 1–4: it carries one run's state in
        // fields — record, context, agent output, progress row.
        builder.Register(ctx => new Step05MacroAlignerHandler(
                logger: LogManager.GetLogger(nameof(Step05MacroAlignerHandler)),
                options: ctx.Resolve<NavSyncOptions>(),
                progress: ctx.Resolve<IIsinProgressStore>(),
                contexts: ctx.Resolve<IMacroContextStore>(),
                agent: ctx.Resolve<IMacroAlignerAgent>(),
                signals: ctx.Resolve<IPipelineSignals>(),
                stepEvents: ctx.Resolve<IStepEventPublisher>()))
            .As<IStep05MacroAligner>()
            .InstancePerDependency();

        // Autofac supplies the Func from the registration above, so the entry point mints
        // a fresh handler per signal without knowing a container exists.
        builder.Register(ctx => new Step05MacroAlignerEntry(
                LogManager.GetLogger(nameof(Step05MacroAlignerEntry)),
                ctx.Resolve<Func<IStep05MacroAligner>>()))
            .As<IStep05MacroAlignerEntry>()
            .SingleInstance();
    }

    /// <summary>
    /// The redesigned step 6 — only what is step 6's own, as for steps 2–5. It has no config
    /// provider: its prompt is a constant in the LLM client. It reads step 3's context store,
    /// registered there, and shares step 1's progress store and buses.
    /// </summary>
    private static void RegisterStep06Services(ContainerBuilder builder)
    {
        // Deliberately not SingleInstance, same as steps 1–5: it carries one run's state in
        // fields — record, context, agent output, progress row.
        builder.Register(ctx => new Step06CatalystTaggerHandler(
                logger: LogManager.GetLogger(nameof(Step06CatalystTaggerHandler)),
                options: ctx.Resolve<NavSyncOptions>(),
                progress: ctx.Resolve<IIsinProgressStore>(),
                contexts: ctx.Resolve<IMacroContextStore>(),
                agent: ctx.Resolve<ICatalystTaggerAgent>(),
                signals: ctx.Resolve<IPipelineSignals>(),
                stepEvents: ctx.Resolve<IStepEventPublisher>()))
            .As<IStep06CatalystTagger>()
            .InstancePerDependency();

        // Autofac supplies the Func from the registration above, so the entry point mints
        // a fresh handler per signal without knowing a container exists.
        builder.Register(ctx => new Step06CatalystTaggerEntry(
                LogManager.GetLogger(nameof(Step06CatalystTaggerEntry)),
                ctx.Resolve<Func<IStep06CatalystTagger>>()))
            .As<IStep06CatalystTaggerEntry>()
            .SingleInstance();
    }

    /// <summary>
    /// The redesigned step 7 — only what is step 7's own, as for steps 2–6. It has no config
    /// provider and reads no context: its one input is step 6's record on the progress row.
    /// It shares step 1's progress store and buses.
    /// </summary>
    private static void RegisterStep07Services(ContainerBuilder builder)
    {
        // Deliberately not SingleInstance, same as steps 1–6: it carries one run's state in
        // fields — record, agent output, progress row.
        builder.Register(ctx => new Step07ThesisValidatorHandler(
                logger: LogManager.GetLogger(nameof(Step07ThesisValidatorHandler)),
                options: ctx.Resolve<NavSyncOptions>(),
                progress: ctx.Resolve<IIsinProgressStore>(),
                agent: ctx.Resolve<IThesisValidatorAgent>(),
                signals: ctx.Resolve<IPipelineSignals>(),
                stepEvents: ctx.Resolve<IStepEventPublisher>()))
            .As<IStep07ThesisValidator>()
            .InstancePerDependency();

        // Autofac supplies the Func from the registration above, so the entry point mints
        // a fresh handler per signal without knowing a container exists.
        builder.Register(ctx => new Step07ThesisValidatorEntry(
                LogManager.GetLogger(nameof(Step07ThesisValidatorEntry)),
                ctx.Resolve<Func<IStep07ThesisValidator>>()))
            .As<IStep07ThesisValidatorEntry>()
            .SingleInstance();
    }

    /// <summary>
    /// The redesigned step 8 — only what is step 8's own, as for steps 2–7. No config
    /// provider, no context, no LLM client: its one input is step 7's record on the progress
    /// row, and its agent is a pure mapping. It shares step 1's progress store and buses.
    /// </summary>
    private static void RegisterStep08Services(ContainerBuilder builder)
    {
        // Deliberately not SingleInstance, same as steps 1–7: it carries one run's state in
        // fields — record, agent output, progress row.
        builder.Register(ctx => new Step08RecommenderHandler(
                logger: LogManager.GetLogger(nameof(Step08RecommenderHandler)),
                options: ctx.Resolve<NavSyncOptions>(),
                progress: ctx.Resolve<IIsinProgressStore>(),
                agent: ctx.Resolve<IRecommenderAgent>(),
                signals: ctx.Resolve<IPipelineSignals>(),
                stepEvents: ctx.Resolve<IStepEventPublisher>()))
            .As<IStep08Recommender>()
            .InstancePerDependency();

        // Autofac supplies the Func from the registration above, so the entry point mints
        // a fresh handler per signal without knowing a container exists.
        builder.Register(ctx => new Step08RecommenderEntry(
                LogManager.GetLogger(nameof(Step08RecommenderEntry)),
                ctx.Resolve<Func<IStep08Recommender>>()))
            .As<IStep08RecommenderEntry>()
            .SingleInstance();
    }

    private static void RegisterStep09Services(ContainerBuilder builder)
    {
        // The JSON file the tab's config editor writes locally; another source in Azure.
        builder.Register(ctx => new JsonBackedStep09ConvictionConfigProvider(
                LogManager.GetLogger(nameof(JsonBackedStep09ConvictionConfigProvider)),
                ctx.Resolve<IPathsService>()))
            .As<IStep09ConvictionConfigProvider>()
            .SingleInstance();

        // Stateless and read-only — every trigger asks the same instance.
        builder.Register(ctx => new Step09Barrier(
                LogManager.GetLogger(nameof(Step09Barrier)),
                ctx.Resolve<NavSyncOptions>(),
                ctx.Resolve<ILatestNavProvider>(),
                ctx.Resolve<IIsinProgressRepository>()))
            .As<IStep09Barrier>()
            .SingleInstance();

        // Deliberately not SingleInstance, same as steps 1–8: it carries one pass's state in
        // fields — run id, week, records, config, agent output.
        builder.Register(ctx => new Step09UniverseEnricherHandler(
                logger: LogManager.GetLogger(nameof(Step09UniverseEnricherHandler)),
                options: ctx.Resolve<NavSyncOptions>(),
                barrier: ctx.Resolve<IStep09Barrier>(),
                progress: ctx.Resolve<IIsinProgressStore>(),
                configProvider: ctx.Resolve<IStep09ConvictionConfigProvider>(),
                agent: ctx.Resolve<IUniverseEnricherAgent>(),
                runIds: ctx.Resolve<IPipelineRunIdFactory>(),
                clock: ctx.Resolve<TimeProvider>(),
                stepEvents: ctx.Resolve<IStepEventPublisher>(),
                signals: ctx.Resolve<IPipelineSignals>()))
            .As<IStep09UniverseEnricher>()
            .InstancePerDependency();

        // Autofac supplies the Func from the registration above, so the entry point mints
        // a fresh handler per pass without knowing a container exists.
        builder.Register(ctx => new Step09UniverseEnricherEntry(
                LogManager.GetLogger(nameof(Step09UniverseEnricherEntry)),
                ctx.Resolve<IStep09Barrier>(),
                ctx.Resolve<Func<IStep09UniverseEnricher>>()))
            .As<IStep09UniverseEnricherEntry>()
            .SingleInstance();
    }

    /// <summary>
    /// The redesigned step 10. Grows one registration per row of its page's implementation
    /// order; Run All keeps <c>PortfolioConstructorAgent</c>'s own registration above.
    /// </summary>
    private static void RegisterStep10Services(ContainerBuilder builder)
    {
        // The JSON file the tab's config editor writes locally; another source in Azure.
        builder.Register(ctx => new JsonBackedStep10PortfolioConfigProvider(
                LogManager.GetLogger(nameof(JsonBackedStep10PortfolioConfigProvider)),
                ctx.Resolve<IPathsService>()))
            .As<IStep10PortfolioConfigProvider>()
            .SingleInstance();

        // Stateless and read-only — the same holdings and structure seams step 1 reads.
        builder.Register(ctx => new Step10PortfolioReader(
                LogManager.GetLogger(nameof(Step10PortfolioReader)),
                ctx.Resolve<IHoldingsProvider>(),
                ctx.Resolve<IPortfolioStructureProvider>()))
            .As<IStep10PortfolioReader>()
            .SingleInstance();

        // Deliberately not SingleInstance, same as steps 1–9: it carries one run's state in
        // fields — run id, week, records, config, portfolio, agent output.
        builder.Register(ctx => new Step10PortfolioConstructorHandler(
                logger: LogManager.GetLogger(nameof(Step10PortfolioConstructorHandler)),
                barrier: ctx.Resolve<IStep09Barrier>(),
                progress: ctx.Resolve<IIsinProgressStore>(),
                configProvider: ctx.Resolve<IStep10PortfolioConfigProvider>(),
                portfolioReader: ctx.Resolve<IStep10PortfolioReader>(),
                agent: ctx.Resolve<IPortfolioConstructorAgent>(),
                runIds: ctx.Resolve<IPipelineRunIdFactory>(),
                clock: ctx.Resolve<TimeProvider>(),
                stepEvents: ctx.Resolve<IStepEventPublisher>(),
                signals: ctx.Resolve<IPipelineSignals>()))
            .As<IStep10PortfolioConstructor>()
            .InstancePerDependency();

        // Autofac supplies the Func from the registration above, so the entry point mints
        // a fresh handler per run without knowing a container exists.
        builder.Register(ctx => new Step10PortfolioConstructorEntry(
                LogManager.GetLogger(nameof(Step10PortfolioConstructorEntry)),
                ctx.Resolve<Func<IStep10PortfolioConstructor>>()))
            .As<IStep10PortfolioConstructorEntry>()
            .SingleInstance();
    }

    /// <summary>
    /// The redesigned step 1 — its fetch seams, its progress store, its outbound buses, the
    /// handler and the front door that drives it. Every host difference lands in this method:
    /// an Azure deployment swaps these registrations and no step code changes.
    /// </summary>
    private static void RegisterStep01Services(ContainerBuilder builder)
    {
        // The three YieldRaccoon reads — its SQLite file locally, a REST client in Azure.
        builder.Register(ctx => new YieldRaccoonSqliteMetadataProvider(
                LogManager.GetLogger(nameof(YieldRaccoonSqliteMetadataProvider)),
                ctx.Resolve<YieldRaccoonDbOptions>()))
            .As<IFundMetadataProvider>()
            .SingleInstance();

        builder.Register(ctx => new YieldRaccoonSqliteSummaryProvider(
                LogManager.GetLogger(nameof(YieldRaccoonSqliteSummaryProvider)),
                ctx.Resolve<YieldRaccoonDbOptions>()))
            .As<IFundSummaryProvider>()
            .SingleInstance();

        builder.Register(ctx => new YieldRaccoonSqliteSnapshotProvider(
                LogManager.GetLogger(nameof(YieldRaccoonSqliteSnapshotProvider)),
                ctx.Resolve<YieldRaccoonDbOptions>()))
            .As<IFundSnapshotProvider>()
            .SingleInstance();

        // The two reads of our own data: positions from the bank store, pinned funds from the
        // hand-written markdown file. The parser is a pure function over a TextReader with no
        // seam of its own, so it is constructed here rather than resolved.
        builder.Register(ctx => new RepositoryBackedHoldingsProvider(
                LogManager.GetLogger(nameof(RepositoryBackedHoldingsProvider)),
                ctx.Resolve<IPositionsRepository>()))
            .As<IHoldingsProvider>()
            .SingleInstance();

        builder.Register(ctx => new MarkdownBackedPortfolioStructureProvider(
                LogManager.GetLogger(nameof(MarkdownBackedPortfolioStructureProvider)),
                ctx.Resolve<IPathsService>(),
                new PortfolioStructureMdParser()))
            .As<IPortfolioStructureProvider>()
            .SingleInstance();

        builder.RegisterType<PipelineRunIdFactory>()
            .As<IPipelineRunIdFactory>()
            .SingleInstance();

        builder.Register(ctx => new RepositoryBackedIsinProgressStore(
                LogManager.GetLogger(nameof(RepositoryBackedIsinProgressStore)),
                ctx.Resolve<IIsinProgressRepository>()))
            .As<IIsinProgressStore>()
            .SingleInstance();

        // One bus instance per stream, same reason as LocalRxNavSignalBus: a publisher and a
        // subscriber on separate instances would not share a stream.
        builder.Register(_ => new LocalRxPipelineSignalBus(
                LogManager.GetLogger(nameof(LocalRxPipelineSignalBus))))
            .As<IPipelineSignals>()
            .As<IPipelineSignalStreams>()
            .SingleInstance();

        builder.Register(_ => new LocalRxStepEventBus(
                LogManager.GetLogger(nameof(LocalRxStepEventBus))))
            .As<IStepEventPublisher>()
            .As<IStepEventSource>()
            .SingleInstance();

        // Deliberately not SingleInstance. The handler carries one run's state in fields —
        // run id, holdings, agent output, progress row — so two funds sharing an instance
        // would overwrite each other's run.
        builder.Register(ctx => new Step01DataLoaderHandler(
                options: ctx.Resolve<NavSyncOptions>(),
                metadata: ctx.Resolve<IFundMetadataProvider>(),
                summary: ctx.Resolve<IFundSummaryProvider>(),
                snapshots: ctx.Resolve<IFundSnapshotProvider>(),
                holdingsProvider: ctx.Resolve<IHoldingsProvider>(),
                structureProvider: ctx.Resolve<IPortfolioStructureProvider>(),
                runIdFactory: ctx.Resolve<IPipelineRunIdFactory>(),
                progress: ctx.Resolve<IIsinProgressStore>(),
                signals: ctx.Resolve<IPipelineSignals>(),
                stepEvents: ctx.Resolve<IStepEventPublisher>(),
                agent: ctx.Resolve<IDataLoaderAgent>(),
                latestNav: ctx.Resolve<ILatestNavProvider>(),
                logger: LogManager.GetLogger(nameof(Step01DataLoaderHandler))))
            .As<IStep01DataLoader>()
            .InstancePerDependency();

        // Autofac supplies the Func from the registration above, so the front door mints a
        // fresh handler per signal without knowing a container exists.
        builder.Register(ctx => new PipelineFrontDoor(
                ctx.Resolve<Func<IStep01DataLoader>>(),
                LogManager.GetLogger(nameof(PipelineFrontDoor))))
            .As<IPipelineFrontDoor>()
            .SingleInstance();
    }

    /// <summary>
    /// Local host only — the stand-in for the Functions app's trigger bindings. A Functions
    /// host never resolves it; nothing else depends on it.
    /// </summary>
    private static void RegisterLocalPipelineHost(ContainerBuilder builder)
    {
        // The scheduler is passed explicitly, never resolved: the desktop app registers
        // IScheduler as its dispatcher scheduler, and signal handling must not run on the UI
        // thread.
        builder.Register(ctx => new LocalPipelineHost(
                LogManager.GetLogger(nameof(LocalPipelineHost)),
                DefaultScheduler.Instance,
                ctx.Resolve<TimeProvider>(),
                ctx.Resolve<INavSignalSource>(),
                ctx.Resolve<IPipelineSignalStreams>(),
                ctx.Resolve<IPipelineFrontDoor>(),
                ctx.Resolve<IStep02MetricsCalculatorEntry>(),
                ctx.Resolve<IStep03MacroAnalystEntry>(),
                ctx.Resolve<IStep04SignalScorerEntry>(),
                ctx.Resolve<IStep05MacroAlignerEntry>(),
                ctx.Resolve<IStep06CatalystTaggerEntry>(),
                ctx.Resolve<IStep07ThesisValidatorEntry>(),
                ctx.Resolve<IStep08RecommenderEntry>(),
                ctx.Resolve<IStep09UniverseEnricherEntry>(),
                ctx.Resolve<IStep10PortfolioConstructorEntry>()))
            .AsSelf()
            .SingleInstance();
    }

    /// <summary>
    /// The host side of NAV Sync, two unrelated settings from their own files:
    /// <see cref="NavSyncOptions"/> (the company filter, <c>navsync.json</c>) and
    /// <see cref="YieldRaccoonSettings"/> (where YR data is read from, one section per source,
    /// <c>yieldraccoon.json</c>). The seams themselves (YR provider, IsinProgress repository,
    /// signal bus, detector) live in <see cref="NavSyncModule"/>, keyed by the backends this
    /// module was built with. See Docs/backend-nav-sync-plan.md.
    /// </summary>
    private static void RegisterNavSyncServices(ContainerBuilder builder)
    {
        builder.Register(ctx => new NavSyncOptions
            {
                CompanyFilter = ctx.Resolve<INavSyncSettingsStore>().Load().CompanyFilter,
            })
            .As<NavSyncOptions>()
            .SingleInstance();

        builder.Register(ctx => ctx.Resolve<IYieldRaccoonSettingsStore>().Load())
            .As<YieldRaccoonSettings>()
            .SingleInstance();

        // The desktop user signs in to the YieldRaccoon backend through the browser. The same
        // instance is the UI's sign-in and the token source of the backend's HTTP client.
        builder.Register(ctx => new YieldRaccoonInteractiveSignIn(
                LogManager.GetLogger(nameof(YieldRaccoonInteractiveSignIn)),
                ctx.Resolve<YieldRaccoonSettings>().Backend,
                SettingsDirectory(ctx),
                options => new InteractiveBrowserCredential(options)))
            .AsSelf()
            .As<IYieldRaccoonSignIn>()
            .SingleInstance();
        builder.Register(ctx => new YieldRaccoonBackendCredential(ctx.Resolve<YieldRaccoonInteractiveSignIn>()))
            .AsSelf()
            .SingleInstance();
    }

    /// <summary>The folder holding <c>settings.json</c>; the split-out settings files live beside it.</summary>
    private static string SettingsDirectory(IComponentContext ctx) =>
        Path.GetDirectoryName(ctx.Resolve<IAppSettingsStore>().SettingsFilePath)!;

    /// <summary>
    /// The Foundry deployment of the model picked in settings — e.g. <c>gpt-5.4-1</c> — or
    /// <see cref="FoundryModelIds.Gpt5_4_1"/> when none is picked or it names no deployment.
    /// </summary>
    private static FoundryDeploymentName ResolveDefaultDeploymentName(IComponentContext ctx)
    {
        var models = ctx.Resolve<IAppSettingsStore>().Load().Models;
        var selected = models.Deployments.FirstOrDefault(d => d.ModelId == models.SelectedModelId);
        return string.IsNullOrWhiteSpace(selected?.DeploymentName.Value)
            ? new FoundryDeploymentName(FoundryModelIds.Gpt5_4_1)
            : selected.DeploymentName;
    }

    private const string DefaultSqliteFileName = "fikafinans.db";
    private const string DocumentsAppFolder = "FikaFinans";

    /// <summary>
    /// Build EF Core options for the BankDbContext based on
    /// <see cref="DatabaseSettings.Provider"/>. Default is SQLite at
    /// <c>%USERPROFILE%\Documents\FikaFinans\fikafinans.db</c>; override via
    /// <see cref="DatabaseSettings.Path"/>. Provider <c>"InMemory"</c> keeps the
    /// legacy transient store for tests; <c>"AzureTables"</c> is reserved for Phase 6.
    /// </summary>
    internal static DbContextOptions<BankDbContext> BuildBankDbContextOptions(DatabaseSettings db)
    {
        var optsBuilder = new DbContextOptionsBuilder<BankDbContext>();

        var provider = string.IsNullOrWhiteSpace(db.Provider) ? "Sqlite" : db.Provider.Trim();

        if (string.Equals(provider, "InMemory", StringComparison.OrdinalIgnoreCase))
        {
            optsBuilder.UseInMemoryDatabase("FikaFinansBankDb");
        }
        else if (string.Equals(provider, "AzureTables", StringComparison.OrdinalIgnoreCase))
        {
            throw new NotImplementedException(
                "Database.Provider 'AzureTables' is reserved for Phase 6 of the storage migration and is not yet wired up. " +
                "Use 'Sqlite' (default) or 'InMemory'.");
        }
        else if (string.Equals(provider, "Sqlite", StringComparison.OrdinalIgnoreCase))
        {
            var path = ResolveSqlitePath(db.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            optsBuilder.UseSqlite($"Data Source={path}");
        }
        else
        {
            throw new InvalidOperationException(
                $"Unknown Database.Provider '{db.Provider}'. Expected 'Sqlite', 'InMemory', or 'AzureTables'.");
        }

        return optsBuilder.Options;
    }

    private static string ResolveSqlitePath(string configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
            return configured;

        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(docs, DocumentsAppFolder, DefaultSqliteFileName);
    }
}
