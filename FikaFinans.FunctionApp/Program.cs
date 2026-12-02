using Azure.Monitor.OpenTelemetry.Exporter;

using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Azure.Functions.Worker.OpenTelemetry;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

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

builder.Build().Run();
