using System.Text;
using System.Text.Json;

using AutoFixture;
using AutoFixture.AutoMoq;

using Azure;
using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;

using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Identifiers;
using FikaFinans.Infrastructure.Pipeline.Signals;

namespace FikaFinans.Infrastructure.Tests.Pipeline.Signals;

/// <summary>
/// Runs against Azurite (local Azure Storage emulator). Each test gets its own throwaway
/// queue; with Azurite not running every test is ignored, not failed.
/// </summary>
[TestFixture]
[TestOf(typeof(QueueStorageNavSignalPublisher))]
public sealed class QueueStorageNavSignalPublisherTests
{
    // Azurite's well-known development account — public, not a secret.
    private const string Azurite = "UseDevelopmentStorage=true";

    private static readonly DateTimeOffset June5 = new(2026, 6, 5, 0, 0, 0, TimeSpan.Zero);

    private IFixture _fixture = null!;
    private string _queueName = null!;
    private QueueClient _raw = null!;
    private QueueStorageNavSignalPublisher _sut = null!;

    [SetUp]
    public async Task SetUp()
    {
        // No retries: an absent emulator should be reported at once, not after backoff.
        _queueName = $"q{Guid.NewGuid():N}";
        _raw = new QueueClient(Azurite, _queueName, Options(QueueMessageEncoding.None));

        try
        {
            await _raw.CreateIfNotExistsAsync();
        }
        catch (Exception ex) when (ex is RequestFailedException or AggregateException or HttpRequestException)
        {
            Assert.Ignore($"Azurite not reachable on 127.0.0.1:10001 — {ex.GetType().Name}");
        }

        _fixture = new Fixture().Customize(new AutoMoqCustomization());
        _fixture.Inject(_raw);
        _sut = _fixture.Create<QueueStorageNavSignalPublisher>();
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_sut is not null)
            await _raw.DeleteIfExistsAsync();
    }

    private static QueueClientOptions Options(QueueMessageEncoding encoding) => new()
    {
        MessageEncoding = encoding,
        Retry = { MaxRetries = 0, NetworkTimeout = TimeSpan.FromSeconds(3) },
    };

    private static NavChangeSignal Signal(string isin, string company = "Schroder") =>
        new(new Isin(isin), June5, new Company(company));

    // What the Functions queue trigger does: it Base64-decodes every message by default.
    private async Task<string[]> ReadAsTheTriggerAsync()
    {
        var base64Reader = new QueueClient(Azurite, _queueName, Options(QueueMessageEncoding.Base64));
        PeekedMessage[] peeked = await base64Reader.PeekMessagesAsync(maxMessages: 32);
        return peeked.Select(m => m.Body.ToString()).ToArray();
    }

    [Test]
    public void QueueName_IsTheFrontDoor()
    {
        // Assert
        Assert.That(QueueStorageNavSignalPublisher.QueueName, Is.EqualTo("pipeline-start"));
    }

    [Test]
    public async Task PublishAsync_ThreeSignals_SendsOneMessagePerFund()
    {
        // Arrange
        var signals = new[] { Signal("SE0000000001"), Signal("SE0000000002"), Signal("SE0000000003") };

        // Act
        await _sut.PublishAsync(signals);

        // Assert
        var bodies = await ReadAsTheTriggerAsync();
        var isins = bodies.Select(b => JsonDocument.Parse(b).RootElement.GetProperty("isin").GetString());
        Assert.That(isins, Is.EquivalentTo(new[] { "SE0000000001", "SE0000000002", "SE0000000003" }));
    }

    [Test]
    public async Task PublishAsync_Message_IsCamelCaseJsonWithIsinNavDateAndCompany()
    {
        // Act
        await _sut.PublishAsync([Signal("SE0000000001", "Schroder")]);

        // Assert
        var body = (await ReadAsTheTriggerAsync()).Single();
        var root = JsonDocument.Parse(body).RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("isin").GetString(), Is.EqualTo("SE0000000001"));
            Assert.That(root.GetProperty("navDate").GetDateTimeOffset(), Is.EqualTo(June5));
            Assert.That(root.GetProperty("company").GetString(), Is.EqualTo("Schroder"));
            Assert.That(root.EnumerateObject().Count(), Is.EqualTo(3), "a signal, not a payload");
        });
    }

    [Test]
    public async Task PublishAsync_OnTheWire_IsBase64()
    {
        // Act
        await _sut.PublishAsync([Signal("SE0000000001")]);

        // Assert
        PeekedMessage[] peeked = await _raw.PeekMessagesAsync(maxMessages: 32);
        var wire = peeked.Single().Body.ToString();
        var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(wire));
        Assert.That(JsonDocument.Parse(decoded).RootElement.GetProperty("isin").GetString(), Is.EqualTo("SE0000000001"));
    }

    [Test]
    public async Task PublishAsync_Message_ReadsBackAsTheSameSignal()
    {
        // Arrange
        var signal = Signal("SE0000000001", "Schroder");

        // Act
        await _sut.PublishAsync([signal]);

        // Assert
        var body = (await ReadAsTheTriggerAsync()).Single();
        var message = JsonSerializer.Deserialize<NavChangeMessage>(body, NavChangeMessage.Json)!;
        Assert.That(message.ToSignal(), Is.EqualTo(signal));
    }

    [Test]
    public async Task PublishAsync_Empty_SendsNothing()
    {
        // Act
        await _sut.PublishAsync([]);

        // Assert
        Assert.That(await ReadAsTheTriggerAsync(), Is.Empty);
    }

    [Test]
    public async Task PublishAsync_Null_SendsNothing()
    {
        // Act
        await _sut.PublishAsync(null!);

        // Assert
        Assert.That(await ReadAsTheTriggerAsync(), Is.Empty);
    }

    [Test]
    public async Task PublishAsync_QueueMissing_Throws()
    {
        // Arrange: the code never creates queues; they're made by hand in the portal.
        await _raw.DeleteAsync();

        // Act & Assert
        Assert.That(async () => await _sut.PublishAsync([Signal("SE0000000001")]),
            Throws.InstanceOf<RequestFailedException>());
    }
}
