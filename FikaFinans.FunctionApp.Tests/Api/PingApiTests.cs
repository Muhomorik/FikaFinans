using AutoFixture;
using AutoFixture.AutoMoq;

using FikaFinans.FunctionApp.Api;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Time.Testing;

namespace FikaFinans.FunctionApp.Tests.Api;

[TestFixture]
[TestOf(typeof(PingApi))]
public sealed class PingApiTests
{
    private IFixture _fixture = null!;
    private FakeTimeProvider _timeProvider = null!;
    private PingApi _sut = null!;

    [SetUp]
    public void SetUp()
    {
        _fixture = new Fixture().Customize(new AutoMoqCustomization());

        // Frozen clock — the response echoes "now", so the test pins it.
        _timeProvider = new FakeTimeProvider(_fixture.Create<DateTimeOffset>());
        _fixture.Inject<TimeProvider>(_timeProvider);

        _sut = _fixture.Create<PingApi>();
    }

    [Test]
    [TestOf(nameof(PingApi.Ping))]
    public void Ping_AnyRequest_ReturnsOkWithStatusAndCurrentUtc()
    {
        // Arrange
        var request = new DefaultHttpContext().Request;

        // Act
        var result = _sut.Ping(request);

        // Assert — the payload is an anonymous type, so read it via reflection.
        Assert.That(result, Is.InstanceOf<OkObjectResult>());
        var value = ((OkObjectResult)result).Value!;
        Assert.That(value.GetType().GetProperty("status")!.GetValue(value), Is.EqualTo("ok"));
        Assert.That(value.GetType().GetProperty("utc")!.GetValue(value), Is.EqualTo(_timeProvider.GetUtcNow()));
    }
}
