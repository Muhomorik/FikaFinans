using Microsoft.Extensions.Logging;

using NLog;
using NLog.Config;
using NLog.Extensions.Logging;

namespace FikaFinans.FunctionApp.DependencyInjection;

/// <summary>
/// Sends NLog output — Application and Infrastructure log through NLog — into the host's
/// <see cref="ILoggerFactory"/>, so it lands in the Functions console and Application Insights.
/// </summary>
public static class NLogForwarding
{
    /// <summary>
    /// Routes every NLog logger to the <see cref="Microsoft.Extensions.Logging.ILogger"/> of the
    /// same name. Levels are filtered by the host's logging config, not by NLog.
    /// </summary>
    /// <param name="setup">NLog setup, e.g. <c>LogManager.Setup()</c>.</param>
    /// <param name="loggerFactory">The host's logger factory.</param>
    public static void Configure(ISetupBuilder setup, ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        setup.LoadConfiguration(config => config
            .ForLogger()
            .FilterMinLevel(NLog.LogLevel.Trace)
            .WriteTo(new MicrosoftILoggerTarget(loggerFactory)
            {
                Name = "host",
                LoggerName = "${logger}",
                Layout = "${message}",
            }));
    }
}
