using AutoFixture;
using AutoFixture.AutoMoq;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Domain.Funds;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace FikaFinans.Application.Tests.Pipeline.Signals;

[TestFixture]
[TestOf(typeof(NavCheckRunner))]
public sealed class NavCheckRunnerTests
{
    private static readonly DateTimeOffset June5 = new(2026, 6, 5, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = new(2026, 6, 5, 6, 30, 0, TimeSpan.Zero);

    private IFixture _fixture = null!;
    private Mock<ILatestNavProvider> _yieldRaccoon = null!;
    private Mock<INavSyncSnapshotStore> _snapshot = null!;
    private Mock<INavChangeDetector> _detector = null!;

    [SetUp]
    public void SetUp()
    {
        _fixture = new Fixture().Customize(new AutoMoqCustomization());
        _yieldRaccoon = _fixture.Freeze<Mock<ILatestNavProvider>>();
        _snapshot = _fixture.Freeze<Mock<INavSyncSnapshotStore>>();
        _detector = _fixture.Freeze<Mock<INavChangeDetector>>();
        _fixture.Inject<TimeProvider>(new FakeTimeProvider(Now));

        SetupDetector();
    }

    private NavCheckRunner CreateSut() => _fixture.Create<NavCheckRunner>();

    private static FundNavInfo Fund(string isin) => new(isin, June5, "Schroder", $"Fund {isin}");

    private void SetupYieldRaccoon(params FundNavInfo[] funds) =>
        _yieldRaccoon
            .Setup(x => x.GetLatestNavDatesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(funds);

    private void SetupDetector(params NavChangeSignal[] signals) =>
        _detector
            .Setup(x => x.DetectAndPublishAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(signals);

    [Test]
    public async Task RunAsync_FundsRead_SavesThemStampedWithNow()
    {
        // Arrange
        var funds = new[] { Fund("LU0000000001"), Fund("LU0000000002") };
        SetupYieldRaccoon(funds);

        // Act
        await CreateSut().RunAsync();

        // Assert
        _snapshot.Verify(x => x.SaveAsync(funds, Now, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task RunAsync_FundsRead_DetectsOnlyAfterSaving()
    {
        // Arrange — the detector reads the snapshot, so it must see this check's save.
        SetupYieldRaccoon(Fund("LU0000000001"));
        var calls = new List<string>();
        _snapshot
            .Setup(x => x.SaveAsync(It.IsAny<IReadOnlyList<FundNavInfo>>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("save"))
            .Returns(Task.CompletedTask);
        _detector
            .Setup(x => x.DetectAndPublishAsync(It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("detect"))
            .ReturnsAsync(Array.Empty<NavChangeSignal>());

        // Act
        await CreateSut().RunAsync();

        // Assert
        Assert.That(calls, Is.EqualTo(new[] { "save", "detect" }));
    }

    [Test]
    public async Task RunAsync_FundsRead_ReturnsThePublishedSignals()
    {
        // Arrange
        SetupYieldRaccoon(Fund("LU0000000001"));
        var signal = new NavChangeSignal("LU0000000001", June5, Company.From("Schroder"));
        SetupDetector(signal);

        // Act
        var result = await CreateSut().RunAsync();

        // Assert
        Assert.That(result, Is.EqualTo(new[] { signal }));
    }

    [Test]
    public void RunAsync_YieldRaccoonFails_SavesAndPublishesNothing()
    {
        // Arrange
        _yieldRaccoon
            .Setup(x => x.GetLatestNavDatesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("YR asleep"));

        // Act + Assert — the failure reaches the timer, so the run shows as failed.
        Assert.That(async () => await CreateSut().RunAsync(), Throws.TypeOf<HttpRequestException>());
        _snapshot.Verify(
            x => x.SaveAsync(It.IsAny<IReadOnlyList<FundNavInfo>>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _detector.Verify(x => x.DetectAndPublishAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task RunAsync_YieldRaccoonListsNoFunds_KeepsTheOldSnapshotAndPublishesNothing()
    {
        // Arrange — e.g. no base URL set: an empty read must not wipe the last good snapshot.
        SetupYieldRaccoon();

        // Act
        var result = await CreateSut().RunAsync();

        // Assert
        Assert.That(result, Is.Empty);
        _snapshot.Verify(
            x => x.SaveAsync(It.IsAny<IReadOnlyList<FundNavInfo>>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _detector.Verify(x => x.DetectAndPublishAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task RunAsync_Cancellable_PassesTheTokenToEveryCall()
    {
        // Arrange
        SetupYieldRaccoon(Fund("LU0000000001"));
        using var cts = new CancellationTokenSource();

        // Act
        await CreateSut().RunAsync(cts.Token);

        // Assert
        _yieldRaccoon.Verify(x => x.GetLatestNavDatesAsync(cts.Token), Times.Once);
        _snapshot.Verify(x => x.SaveAsync(It.IsAny<IReadOnlyList<FundNavInfo>>(), Now, cts.Token), Times.Once);
        _detector.Verify(x => x.DetectAndPublishAsync(cts.Token), Times.Once);
    }
}
