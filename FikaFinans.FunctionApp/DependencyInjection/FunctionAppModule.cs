using Autofac;

using FikaFinans.Application.Pipeline.Signals;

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

    protected override void Load(ContainerBuilder builder)
    {
        builder.Register(_ => ReadNavSyncOptions(configuration))
            .As<NavSyncOptions>()
            .SingleInstance();
    }

    // No YR database path here — the Function App reads YieldRaccoon over HTTP.
    private static NavSyncOptions ReadNavSyncOptions(IConfiguration configuration) =>
        new() { CompanyFilter = configuration.GetSection(NavSyncSection)["CompanyFilter"] ?? string.Empty };
}
