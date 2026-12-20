using System.Reflection;

using AutoFixture;
using AutoFixture.AutoMoq;

using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Domain.Funds;
using FikaFinans.FunctionApp.Api;

using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

using Moq;

namespace FikaFinans.FunctionApp.Tests.Api;

[TestFixture]
[TestOf(typeof(NavCheckTimer))]
public sealed class NavCheckTimerTests
{
    private static readonly DateTimeOffset June5 = new(2026, 6, 5, 0, 0, 0, TimeSpan.Zero);

    private IFixture _fixture = null!;
    private Mock<INavCheckRunner> _runner = null!;
    private Mock<ILogger<NavCheckTimer>> _logger = null!;

    [SetUp]
    public void SetUp()
    {
        _fixture = new Fixture().Customize(new AutoMoqCustomization());
        _runner = _fixture.Freeze<Mock<INavCheckRunner>>();
        _logger = _fixture.Freeze<Mock<ILogger<NavCheckTimer>>>();
        _logger.Setup(x => x.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        _runner.Setup(x => x.RunAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
    }

    private NavCheckTimer CreateSut() => _fixture.Create<NavCheckTimer>();

    private void VerifyLogged(LogLevel level, Times times) =>
        _logger.Verify(
            x => x.Log(
                level,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            times);

    [Test]
    public void Run_Schedule_ComesFromTheCheckScheduleAppSetting()
    {
        // Arrange — the documented setting: NavSync__CheckSchedule in App Settings.
        var parameter = typeof(NavCheckTimer).GetMethod(nameof(NavCheckTimer.Run))!.GetParameters()[0];

        // Act
        var trigger = parameter.GetCustomAttribute<TimerTriggerAttribute>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(trigger, Is.Not.Null);
            Assert.That(trigger!.Schedule, Is.EqualTo("%NavSync:CheckSchedule%"));
            Assert.That(trigger.RunOnStartup, Is.False);
        });
    }

    [Test]
    public async Task Run_Fires_RunsOneNavCheck()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        // Act
        await CreateSut().Run(new TimerInfo(), cts.Token);

        // Assert
        _runner.Verify(x => x.RunAsync(cts.Token), Times.Once);
    }

    [Test]
    public async Task Run_SignalsPublished_LogsTheCount()
    {
        // Arrange
        _runner
            .Setup(x => x.RunAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new NavChangeSignal("LU0000000001", June5, Company.From("Schroder"))]);

        // Act
        await CreateSut().Run(new TimerInfo(), CancellationToken.None);

        // Assert
        VerifyLogged(LogLevel.Information, Times.AtLeastOnce());
        VerifyLogged(LogLevel.Error, Times.Never());
    }

    [Test]
    public async Task Run_PastDue_WarnsAndStillRuns()
    {
        // Act — e.g. the app was down at the scheduled time; a late check is still worth it.
        await CreateSut().Run(new TimerInfo { IsPastDue = true }, CancellationToken.None);

        // Assert
        VerifyLogged(LogLevel.Warning, Times.Once());
        _runner.Verify(x => x.RunAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Run_CheckFails_LogsAndRethrowsSoTheRunShowsAsFailed()
    {
        // Arrange
        var failure = new HttpRequestException("YR asleep");
        _runner.Setup(x => x.RunAsync(It.IsAny<CancellationToken>())).ThrowsAsync(failure);

        // Act
        var ex = await Assert.CatchAsync(() => CreateSut().Run(new TimerInfo(), CancellationToken.None));

        // Assert
        Assert.That(ex, Is.SameAs(failure));
        VerifyLogged(LogLevel.Error, Times.Once());
    }
}
