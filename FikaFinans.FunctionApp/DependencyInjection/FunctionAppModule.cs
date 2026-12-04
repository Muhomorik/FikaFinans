using Autofac;

using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Settings;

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

    protected override void Load(ContainerBuilder builder)
    {
        builder.Register(_ => ReadNavSyncOptions(configuration))
            .As<NavSyncOptions>()
            .SingleInstance();

        // Missing section or keys → empty sections → the source reports "not configured".
        builder.Register(_ => configuration.GetSection(YieldRaccoonSection).Get<YieldRaccoonSettings>() ?? new YieldRaccoonSettings())
            .As<YieldRaccoonSettings>()
            .SingleInstance();
    }

    private static NavSyncOptions ReadNavSyncOptions(IConfiguration configuration) =>
        new() { CompanyFilter = configuration.GetSection(NavSyncSection)["CompanyFilter"] ?? string.Empty };
}
