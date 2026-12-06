using AutoFixture;
using AutoFixture.AutoMoq;
using Azure.Core;
using FikaFinans.Infrastructure.YieldRaccoon;
using Moq;

namespace FikaFinans.Infrastructure.Tests.YieldRaccoon;

[TestFixture]
[TestOf(typeof(BearerTokenHandler))]
public sealed class BearerTokenHandlerTests
{
    private const string Scope = "api://00000000-0000-0000-0000-000000000002/.default";
    private const string Token = "fake-access-token";

    private IFixture _fixture = null!;
    private Mock<TokenCredential> _credential = null!;
    private StubHttpMessageHandler _network = null!;

    [SetUp]
    public void SetUp()
    {
        _fixture = new Fixture().Customize(new AutoMoqCustomization());
        _fixture.Inject(new YieldRaccoonBackendOptions { BaseUrl = "https://yr.example", Scope = Scope });
        _credential = _fixture.Freeze<Mock<TokenCredential>>();
        _credential
            .Setup(x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AccessToken(Token, DateTimeOffset.UtcNow.AddHours(1)));
        _network = new StubHttpMessageHandler();
    }

    [TearDown]
    public void TearDown() => _network.Dispose();

    private HttpMessageInvoker CreateInvoker()
    {
        var sut = _fixture.Create<BearerTokenHandler>();
        sut.InnerHandler = _network;
        return new HttpMessageInvoker(sut);
    }

    private static HttpRequestMessage Request() => new(HttpMethod.Get, "https://yr.example/api/fund-nav/latest");

    [Test]
    public async Task SendAsync_ScopeSet_AddsBearerTokenFromCredential()
    {
        // Arrange
        using var invoker = CreateInvoker();

        // Act
        await invoker.SendAsync(Request(), CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            var sent = _network.Requests.Single();
            Assert.That(sent.Headers.Authorization?.Scheme, Is.EqualTo("Bearer"));
            Assert.That(sent.Headers.Authorization?.Parameter, Is.EqualTo(Token));
            _credential.Verify(
                x => x.GetTokenAsync(It.Is<TokenRequestContext>(c => c.Scopes.SequenceEqual(new[] { Scope })), It.IsAny<CancellationToken>()),
                Times.Once);
        });
    }

    [Test]
    public async Task SendAsync_NoScope_ThrowsAndSendsNothing()
    {
        // Arrange — the API client ID is not set, so there is nothing to ask a token for.
        _fixture.Inject(new YieldRaccoonBackendOptions { BaseUrl = "https://yr.example" });
        using var invoker = CreateInvoker();

        // Act & Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => invoker.SendAsync(Request(), CancellationToken.None));
        Assert.Multiple(() =>
        {
            Assert.That(ex!.Message, Does.Contain("API client ID"));
            Assert.That(_network.Requests, Is.Empty);
            _credential.Verify(
                x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()), Times.Never);
        });
    }
}
