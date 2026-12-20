using AutoFixture;
using AutoFixture.AutoMoq;
using FikaFinans.Application.Pipeline.Signals;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace FikaFinans.Application.Tests.Pipeline.Signals;

[TestFixture]
[TestOf(typeof(LiveNavCheckTime))]
public sealed class LiveNavCheckTimeTests
{
    [Test]
    public async Task GetCheckedAtAsync_LiveRead_IsNow()
    {
        // Arrange — WPF reads YR with every overview, so YR was checked just now.
        var now = new DateTimeOffset(2026, 12, 7, 9, 15, 0, TimeSpan.Zero);
        var fixture = new Fixture().Customize(new AutoMoqCustomization());
        fixture.Inject<TimeProvider>(new FakeTimeProvider(now));

        // Act
        var result = await fixture.Create<LiveNavCheckTime>().GetCheckedAtAsync();

        // Assert
        Assert.That(result, Is.EqualTo(now));
    }
}

[TestFixture]
[TestOf(typeof(SnapshotNavCheckTime))]
public sealed class SnapshotNavCheckTimeTests
{
    private static readonly DateTimeOffset CheckedAt = new(2026, 12, 7, 6, 30, 0, TimeSpan.Zero);

    private IFixture _fixture = null!;
    private Mock<INavSyncSnapshotStore> _store = null!;

    [SetUp]
    public void SetUp()
    {
        _fixture = new Fixture().Customize(new AutoMoqCustomization());
        _store = _fixture.Freeze<Mock<INavSyncSnapshotStore>>();
    }

    [Test]
    public async Task GetCheckedAtAsync_SavedSnapshot_IsItsCheckTime()
    {
        // Arrange
        _store
            .Setup(x => x.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NavSyncSnapshot(CheckedAt, [new FundNavInfo("LU0000000001", CheckedAt.Date, "Schroder")]));

        // Act
        var result = await _fixture.Create<SnapshotNavCheckTime>().GetCheckedAtAsync();

        // Assert
        Assert.That(result, Is.EqualTo(CheckedAt));
    }

    [Test]
    public async Task GetCheckedAtAsync_NoCheckYet_IsNull()
    {
        // Arrange
        _store.Setup(x => x.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(NavSyncSnapshot.Empty);

        // Act
        var result = await _fixture.Create<SnapshotNavCheckTime>().GetCheckedAtAsync();

        // Assert
        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task GetCheckedAtAsync_Cancellable_PassesTheTokenToTheStore()
    {
        // Arrange
        _store.Setup(x => x.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(NavSyncSnapshot.Empty);
        using var cts = new CancellationTokenSource();

        // Act
        await _fixture.Create<SnapshotNavCheckTime>().GetCheckedAtAsync(cts.Token);

        // Assert
        _store.Verify(x => x.GetAsync(cts.Token), Times.Once);
    }
}
