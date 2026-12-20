using FikaFinans.FunctionApp.DependencyInjection;

using Microsoft.Extensions.Logging;

using Moq;

using NLog;

namespace FikaFinans.FunctionApp.Tests.DependencyInjection;

[TestFixture]
[TestOf(typeof(NLogForwarding))]
public sealed class NLogForwardingTests
{
    private LogFactory _nlog = null!;
    private Mock<ILoggerFactory> _loggerFactory = null!;
    private Mock<Microsoft.Extensions.Logging.ILogger> _logger = null!;

    [SetUp]
    public void SetUp()
    {
        // A private NLog factory, so the test never touches the global LogManager.
        _nlog = new LogFactory();
        _logger = new Mock<Microsoft.Extensions.Logging.ILogger>();
        _logger.Setup(x => x.IsEnabled(It.IsAny<Microsoft.Extensions.Logging.LogLevel>())).Returns(true);
        _loggerFactory = new Mock<ILoggerFactory>();
        _loggerFactory.Setup(x => x.CreateLogger(It.IsAny<string>())).Returns(_logger.Object);
    }

    [TearDown]
    public void TearDown() => _nlog.Dispose();

    /// <summary>
    /// What reached the host logger, formatted the way a real logger formats it — through
    /// the formatter delegate, since the state object is NLog's own type.
    /// </summary>
    private IReadOnlyList<(Microsoft.Extensions.Logging.LogLevel Level, string Message)> Logged() =>
        _logger.Invocations
            .Where(i => i.Method.Name == nameof(Microsoft.Extensions.Logging.ILogger.Log))
            .Select(i => ((Microsoft.Extensions.Logging.LogLevel)i.Arguments[0],
                (string)((Delegate)i.Arguments[4]).DynamicInvoke(i.Arguments[2], i.Arguments[3])!))
            .ToList();

    [Test]
    public void Configure_NLogWarning_ReachesHostLoggerOfSameName()
    {
        // Arrange
        NLogForwarding.Configure(_nlog.Setup(), _loggerFactory.Object);

        // Act
        _nlog.GetLogger("NavChangeDetector").Warn("YR backend NAV read is a placeholder");
        _nlog.Flush();

        // Assert
        _loggerFactory.Verify(x => x.CreateLogger("NavChangeDetector"), Times.AtLeastOnce);
        Assert.That(Logged(), Is.EqualTo(new[] { (Microsoft.Extensions.Logging.LogLevel.Warning, "YR backend NAV read is a placeholder") }));
    }

    [Test]
    public void Configure_NLogError_PassesExceptionThrough()
    {
        // Arrange
        NLogForwarding.Configure(_nlog.Setup(), _loggerFactory.Object);
        var error = new InvalidOperationException("boom");

        // Act
        _nlog.GetLogger("NavChangeDetector").Error(error, "Read failed");
        _nlog.Flush();

        // Assert
        _logger.Verify(x => x.Log(
                Microsoft.Extensions.Logging.LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                error,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Test]
    public void Configure_NLogTrace_IsForwardedForHostToFilter()
    {
        // Arrange
        NLogForwarding.Configure(_nlog.Setup(), _loggerFactory.Object);

        // Act
        _nlog.GetLogger("NavChangeDetector").Trace("detail");
        _nlog.Flush();

        // Assert
        _logger.Verify(x => x.Log(
                Microsoft.Extensions.Logging.LogLevel.Trace,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }
}
