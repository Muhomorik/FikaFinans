using Autofac;

using Autofac.Extensions.DependencyInjection;

using Azure.Monitor.OpenTelemetry.Exporter;

using FikaFinans.FunctionApp.DependencyInjection;
using FikaFinans.Infrastructure.DependencyInjection;

using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Azure.Functions.Worker.OpenTelemetry;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using NLog;

var builder = FunctionsApplication.CreateBuilder(args);

// Local secrets only — in Azure there's no secrets file, so this is a safe no-op.
builder.Configuration.AddUserSecrets(typeof(Program).Assembly, optional: true);

// ASP.NET Core integration: HTTP triggers get HttpRequest / IActionResult.
builder.ConfigureFunctionsWebApplication();

// OpenTelemetry → Application Insights. The exporter needs a connection string,
// so it's only wired up when one exists (Azure sets it; local runs usually don't).
var openTelemetry = builder.Services.AddOpenTelemetry().UseFunctionsWorkerDefaults();
if (!string.IsNullOrWhiteSpace(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
{
    openTelemetry.UseAzureMonitorExporter();
}

// Time source — injected so tests can freeze time.
builder.Services.AddSingleton(TimeProvider.System);

// Autofac on top of the host's services; the backends are the constants below.
builder.ConfigureContainer(new AutofacServiceProviderFactory(), cb => Program.RegisterServices(cb, builder.Configuration));

var host = builder.Build();

// Application and Infrastructure log through NLog — forward it to the host's loggers.
NLogForwarding.Configure(LogManager.Setup(), host.Services.GetRequiredService<ILoggerFactory>());

host.Run();

/// <summary>Function App composition root.</summary>
public partial class Program
{
    /// <summary>Pipeline tables live in Azure Data Tables.</summary>
    public const PipelineStore Storage = PipelineStore.AzureDataTables;

    /// <summary>YieldRaccoon NAV data comes from the YieldRaccoon backend's HTTP API.</summary>
    public const YieldRaccoonSource YieldRaccoon = YieldRaccoonSource.Backend;

    /// <summary>
    /// NAV change detection and the NAV Sync page read the snapshot the NAV check timer saved;
    /// only the timer calls YR, whose backend takes ~60 s to wake on F1.
    /// </summary>
    public const NavDetectionSource Detection = NavDetectionSource.NavSyncSnapshot;

    /// <summary>Pipeline signals travel over Azure Queue Storage.</summary>
    public const MessageBus Bus = MessageBus.QueueStorage;

    /// <summary>The YieldRaccoon backend is called as the app itself (managed identity), no user.</summary>
    public const YieldRaccoonBackendCaller BackendCaller = YieldRaccoonBackendCaller.App;

    /// <summary>
    /// Autofac registrations on top of the host's services. Called by the host at startup
    /// and by the composition tests, so both see the same wiring.
    /// </summary>
    public static void RegisterServices(ContainerBuilder builder, IConfiguration configuration)
    {
        builder.RegisterModule(new FunctionAppModule(configuration));
        builder.RegisterModule(new NavSyncModule(Storage, YieldRaccoon, Bus, BackendCaller, Detection));
    }
}
