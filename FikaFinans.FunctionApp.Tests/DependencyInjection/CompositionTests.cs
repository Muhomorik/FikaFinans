using Autofac;
using Autofac.Extensions.DependencyInjection;

using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Storage.Bank;
using FikaFinans.FunctionApp.Api;
using FikaFinans.FunctionApp.Dtos.Application;
using FikaFinans.Infrastructure.Pipeline.Signals;
using FikaFinans.Infrastructure.Storage.AzureDataTables;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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

    [SetUp]
    public void SetUp()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["NavSync:CompanyFilter"] = "Schroder" })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);

        var builder = new ContainerBuilder();
        builder.Populate(services);
        Program.RegisterServices(builder, configuration);

        _provider = new AutofacServiceProvider(builder.Build());
    }

    [TearDown]
    public void TearDown() => _provider.Dispose();

    [Test]
    public void RegisterServices_FunctionAppSources_ResolveAzureTypes()
    {
        // Act & Assert
        Assert.Multiple(() =>
        {
            Assert.That(_provider.GetRequiredService<ILatestNavProvider>(), Is.InstanceOf<YieldRaccoonBackendNavProvider>());
            Assert.That(_provider.GetRequiredService<IIsinProgressRepository>(), Is.InstanceOf<AzureDataTablesIsinProgressRepository>());
            Assert.That(_provider.GetRequiredService<INavSignalPublisher>(), Is.InstanceOf<QueueStorageNavSignalPublisher>());
        });
    }

    [Test]
    public void RegisterServices_NavSyncSection_BindsOptions()
    {
        // Act
        var options = _provider.GetRequiredService<NavSyncOptions>();

        // Assert
        Assert.That(options.CompanyFilter, Is.EqualTo("Schroder"));
    }

    [Test]
    public void RegisterServices_NavSyncApi_IsActivatedLikeTheWorkerDoes()
    {
        // Act
        var api = ActivatorUtilities.CreateInstance<NavSyncApi>(_provider);

        // Assert
        Assert.That(api, Is.Not.Null);
    }

    [Test]
    public async Task RegisterServices_NavSyncApi_ServesPlaceholderFunds()
    {
        // Arrange
        var api = ActivatorUtilities.CreateInstance<NavSyncApi>(_provider);

        // Act
        var result = await api.GetOverview(new DefaultHttpContext().Request, CancellationToken.None);

        // Assert — the YR placeholder's funds, none processed yet (the Tables stub is empty).
        Assert.That(result, Is.InstanceOf<OkObjectResult>());
        var dto = (NavSyncOverviewDto)((OkObjectResult)result).Value!;
        Assert.Multiple(() =>
        {
            Assert.That(dto.CompanyFilter, Is.EqualTo("Schroder"));
            Assert.That(dto.Funds, Is.Not.Empty);
            Assert.That(dto.Funds.Select(f => f.Status), Is.All.EqualTo("new"));
            Assert.That(dto.Counts.WillRaise, Is.EqualTo(dto.Counts.Total));
        });
    }
}
