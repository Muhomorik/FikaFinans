using Autofac;

using Azure.Identity;

using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Settings;
using FikaFinans.Infrastructure.Storage.AzureDataTables;
using FikaFinans.Infrastructure.Storage.AzureQueues;
using FikaFinans.Infrastructure.YieldRaccoon;

using Microsoft.Extensions.Configuration;

namespace FikaFinans.FunctionApp.DependencyInjection;

/// <summary>
/// Function App host settings for the shared modules — the Azure counterpart of what
/// WPF builds from <c>AppSettings</c>. The seams themselves come from <c>NavSyncModule</c>.
/// </summary>
/// <param name="configuration">App settings: <c>local.settings.json</c> locally, App Settings in Azure.</param>
public sealed class FunctionAppModule(IConfiguration configuration) : Autofac.Module
{
    /// <summary>Configuration section for NAV Sync, e.g. <c>NavSync__CompanyFilter</c> in App Settings.</summary>
    public const string NavSyncSection = "NavSync";

    /// <summary>
    /// Configuration section for the YieldRaccoon sources, e.g.
    /// <c>YieldRaccoon__Backend__BaseUrl</c> in App Settings.
    /// </summary>
    public const string YieldRaccoonSection = "YieldRaccoon";

    /// <summary>
    /// Configuration section for the pipeline tables, e.g. <c>AzureTables__ServiceUri</c> in App Settings.
    /// </summary>
    public const string AzureTablesSection = "AzureTables";

    /// <summary>
    /// Configuration section for the pipeline queues, <c>PipelineQueues__queueServiceUri</c> in App
    /// Settings: also the keyless connection a queue trigger reads with <c>Connection = "PipelineQueues"</c>.
    /// </summary>
    public const string PipelineQueuesSection = "PipelineQueues";

    protected override void Load(ContainerBuilder builder)
    {
        builder.Register(_ => configuration.GetSection(PipelineQueuesSection).Get<AzureQueuesOptions>() ?? new AzureQueuesOptions())
            .As<AzureQueuesOptions>()
            .SingleInstance();

        builder.Register(_ => configuration.GetSection(AzureTablesSection).Get<AzureTablesOptions>() ?? new AzureTablesOptions())
            .As<AzureTablesOptions>()
            .SingleInstance();

        builder.Register(_ => ReadNavSyncOptions(configuration))
            .As<NavSyncOptions>()
            .SingleInstance();

        // Missing section or keys → empty sections → the source reports "not configured".
        builder.Register(_ => configuration.GetSection(YieldRaccoonSection).Get<YieldRaccoonSettings>() ?? new YieldRaccoonSettings())
            .As<YieldRaccoonSettings>()
            .SingleInstance();

        // The YieldRaccoon backend is called as this app: managed identity in Azure (it needs the
        // Funds.Read app role), `az login` locally. Keyless — no secret anywhere.
        builder.Register(_ => new YieldRaccoonBackendCredential(new DefaultAzureCredential()))
            .AsSelf()
            .SingleInstance();
    }

    // Binds the same NavSyncSettings WPF stores, so the default lives in one place:
    // a missing key keeps the record's Schroder; an explicit empty value means all companies.
    private static NavSyncOptions ReadNavSyncOptions(IConfiguration configuration)
    {
        var settings = configuration.GetSection(NavSyncSection).Get<NavSyncSettings>() ?? new NavSyncSettings();
        return new NavSyncOptions { CompanyFilter = settings.CompanyFilter ?? NavSyncSettings.DefaultCompanyFilter };
    }
}
