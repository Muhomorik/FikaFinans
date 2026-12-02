using System.Reactive.Linq;
using AutoFixture;
using AutoFixture.AutoMoq;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Domain.Identifiers;
using FikaFinans.Domain.Pipeline;
using FikaFinans.Infrastructure.Pipeline.Signals;

namespace FikaFinans.InfrastructureV2.Tests.Pipeline.Signals;

[TestFixture]
[TestOf(typeof(LocalRxPipelineSignalBus))]
public sealed class LocalRxPipelineSignalBusTests
{
    private static readonly Isin FundIsin = new("LU0000000001");
    private static readonly DateTimeOffset Date = new(2026, 6, 5, 0, 0, 0, TimeSpan.Zero);
    private static readonly PipelineRunId RunId = new("run-1");

    private IFixture _fixture = null!;

    [SetUp]
    public void SetUp() => _fixture = new Fixture().Customize(new AutoMoqCustomization());

    [Test]
    public async Task PublishAsync_Step01Done_PushesSignalToSubscribers()
    {
        // Arrange
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();
        var received = new List<IPipelineSignal>();
        using var sub = sut.Signals.Subscribe(received.Add);
        var signal = new Step01DoneSignal(FundIsin, Date, RunId);

        // Act
        await sut.PublishAsync(signal);

        // Assert
        Assert.That(received, Is.EqualTo(new IPipelineSignal[] { signal }));
    }

    [Test]
    public async Task PublishAsync_Step02Done_PushesSignalToSubscribers()
    {
        // Arrange
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();
        var received = new List<IPipelineSignal>();
        using var sub = sut.Signals.Subscribe(received.Add);
        var signal = new Step02DoneSignal(FundIsin, Date, RunId);

        // Act
        await sut.PublishAsync(signal);

        // Assert
        Assert.That(received, Is.EqualTo(new IPipelineSignal[] { signal }));
    }

    [Test]
    public async Task PublishAsync_Step03Done_PushesSignalToSubscribers()
    {
        // Arrange
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();
        var received = new List<IPipelineSignal>();
        using var sub = sut.Signals.Subscribe(received.Add);
        var signal = new Step03DoneSignal(FundIsin, Date, RunId);

        // Act
        await sut.PublishAsync(signal);

        // Assert
        Assert.That(received, Is.EqualTo(new IPipelineSignal[] { signal }));
    }

    [Test]
    public async Task PublishAsync_Step04Done_PushesSignalToSubscribers()
    {
        // Arrange
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();
        var received = new List<IPipelineSignal>();
        using var sub = sut.Signals.Subscribe(received.Add);
        var signal = new Step04DoneSignal(FundIsin, Date, RunId);

        // Act
        await sut.PublishAsync(signal);

        // Assert
        Assert.That(received, Is.EqualTo(new IPipelineSignal[] { signal }));
    }

    [Test]
    public async Task PublishAsync_Step05Done_PushesSignalToSubscribers()
    {
        // Arrange
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();
        var received = new List<IPipelineSignal>();
        using var sub = sut.Signals.Subscribe(received.Add);
        var signal = new Step05DoneSignal(FundIsin, Date, RunId);

        // Act
        await sut.PublishAsync(signal);

        // Assert
        Assert.That(received, Is.EqualTo(new IPipelineSignal[] { signal }));
    }

    [Test]
    public async Task PublishAsync_Step06Done_PushesSignalToSubscribers()
    {
        // Arrange
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();
        var received = new List<IPipelineSignal>();
        using var sub = sut.Signals.Subscribe(received.Add);
        var signal = new Step06DoneSignal(FundIsin, Date, RunId);

        // Act
        await sut.PublishAsync(signal);

        // Assert
        Assert.That(received, Is.EqualTo(new IPipelineSignal[] { signal }));
    }

    [Test]
    public async Task PublishAsync_Step07Done_PushesSignalToSubscribers()
    {
        // Arrange
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();
        var received = new List<IPipelineSignal>();
        using var sub = sut.Signals.Subscribe(received.Add);
        var signal = new Step07DoneSignal(FundIsin, Date, RunId);

        // Act
        await sut.PublishAsync(signal);

        // Assert
        Assert.That(received, Is.EqualTo(new IPipelineSignal[] { signal }));
    }

    [Test]
    public async Task PublishAsync_Step08Done_PushesSignalToSubscribers()
    {
        // Arrange
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();
        var received = new List<IPipelineSignal>();
        using var sub = sut.Signals.Subscribe(received.Add);
        var signal = new Step08DoneSignal(FundIsin, Date, RunId);

        // Act
        await sut.PublishAsync(signal);

        // Assert
        Assert.That(received, Is.EqualTo(new IPipelineSignal[] { signal }));
    }

    [Test]
    public async Task PublishAsync_Step09Done_PushesThePassSignalToSubscribers()
    {
        // Arrange — one per pass, naming no fund, on the same stream as the per-fund hand-offs.
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();
        var received = new List<IPipelineSignal>();
        using var sub = sut.Signals.Subscribe(received.Add);
        var signal = new Step09DoneSignal(RunId);

        // Act
        await sut.PublishAsync(signal);

        // Assert
        Assert.That(received, Is.EqualTo(new IPipelineSignal[] { signal }));
    }

    [Test]
    public async Task Signals_FilteredByType_KeepsStepsApart()
    {
        // Arrange â each step listens for its predecessor's signal on the same stream it
        // publishes its own to, so its own must never look like a trigger.
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();
        var step01 = new List<Step01DoneSignal>();
        var step02 = new List<Step02DoneSignal>();
        var step03 = new List<Step03DoneSignal>();
        var step04 = new List<Step04DoneSignal>();
        var step05 = new List<Step05DoneSignal>();
        var step06 = new List<Step06DoneSignal>();
        var step07 = new List<Step07DoneSignal>();
        var step08 = new List<Step08DoneSignal>();
        var step09 = new List<Step09DoneSignal>();
        var step10 = new List<Step10DoneSignal>();
        using var sub01 = sut.Signals.OfType<Step01DoneSignal>().Subscribe(step01.Add);
        using var sub02 = sut.Signals.OfType<Step02DoneSignal>().Subscribe(step02.Add);
        using var sub03 = sut.Signals.OfType<Step03DoneSignal>().Subscribe(step03.Add);
        using var sub04 = sut.Signals.OfType<Step04DoneSignal>().Subscribe(step04.Add);
        using var sub05 = sut.Signals.OfType<Step05DoneSignal>().Subscribe(step05.Add);
        using var sub06 = sut.Signals.OfType<Step06DoneSignal>().Subscribe(step06.Add);
        using var sub07 = sut.Signals.OfType<Step07DoneSignal>().Subscribe(step07.Add);
        using var sub08 = sut.Signals.OfType<Step08DoneSignal>().Subscribe(step08.Add);
        using var sub09 = sut.Signals.OfType<Step09DoneSignal>().Subscribe(step09.Add);
        using var sub10 = sut.Signals.OfType<Step10DoneSignal>().Subscribe(step10.Add);

        // Act
        await sut.PublishAsync(new Step01DoneSignal(FundIsin, Date, RunId));
        await sut.PublishAsync(new Step02DoneSignal(FundIsin, Date, RunId));
        await sut.PublishAsync(new Step03DoneSignal(FundIsin, Date, RunId));
        await sut.PublishAsync(new Step04DoneSignal(FundIsin, Date, RunId));
        await sut.PublishAsync(new Step05DoneSignal(FundIsin, Date, RunId));
        await sut.PublishAsync(new Step06DoneSignal(FundIsin, Date, RunId));
        await sut.PublishAsync(new Step07DoneSignal(FundIsin, Date, RunId));
        await sut.PublishAsync(new Step08DoneSignal(FundIsin, Date, RunId));
        await sut.PublishAsync(new Step09DoneSignal(RunId));
        await sut.PublishAsync(new Step10DoneSignal(RunId));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(step01, Has.Count.EqualTo(1));
            Assert.That(step02, Has.Count.EqualTo(1));
            Assert.That(step03, Has.Count.EqualTo(1));
            Assert.That(step04, Has.Count.EqualTo(1));
            Assert.That(step05, Has.Count.EqualTo(1));
            Assert.That(step06, Has.Count.EqualTo(1));
            Assert.That(step07, Has.Count.EqualTo(1));
            Assert.That(step08, Has.Count.EqualTo(1));
            Assert.That(step09, Has.Count.EqualTo(1));
            Assert.That(step10, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task PublishAsync_NullStep02Done_ThrowsArgumentNullException()
    {
        // Arrange
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() => sut.PublishAsync((Step02DoneSignal)null!));
    }

    [Test]
    public async Task PublishAsync_NullStep03Done_ThrowsArgumentNullException()
    {
        // Arrange
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() => sut.PublishAsync((Step03DoneSignal)null!));
    }

    [Test]
    public async Task PublishAsync_NullStep04Done_ThrowsArgumentNullException()
    {
        // Arrange
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() => sut.PublishAsync((Step04DoneSignal)null!));
    }

    [Test]
    public async Task PublishAsync_NullStep05Done_ThrowsArgumentNullException()
    {
        // Arrange
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() => sut.PublishAsync((Step05DoneSignal)null!));
    }

    [Test]
    public async Task PublishAsync_NullStep06Done_ThrowsArgumentNullException()
    {
        // Arrange
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() => sut.PublishAsync((Step06DoneSignal)null!));
    }

    [Test]
    public async Task PublishAsync_NullStep07Done_ThrowsArgumentNullException()
    {
        // Arrange
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() => sut.PublishAsync((Step07DoneSignal)null!));
    }

    [Test]
    public async Task PublishAsync_NullStep08Done_ThrowsArgumentNullException()
    {
        // Arrange
        using var sut = _fixture.Create<LocalRxPipelineSignalBus>();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() => sut.PublishAsync((Step08DoneSignal)null!));
    }
}
