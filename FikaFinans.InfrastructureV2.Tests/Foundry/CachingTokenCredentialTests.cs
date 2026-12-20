using AutoFixture;
using AutoFixture.AutoMoq;
using Azure.Core;
using Azure.Identity;
using FikaFinans.Infrastructure.Foundry;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NLog;

namespace FikaFinans.InfrastructureV2.Tests.Foundry;

[TestFixture]
[TestOf(typeof(CachingTokenCredential))]
public sealed class CachingTokenCredentialTests
{
    private static readonly TokenRequestContext FoundryScope = new(new[] { "https://ai.azure.com/.default" });

    private FakeTimeProvider _clock = null!;
    private Mock<TokenCredential> _inner = null!;
    private CachingTokenCredential _sut = null!;

    [SetUp]
    public void SetUp()
    {
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 20, 0, 0, TimeSpan.Zero));
        var fixture = new Fixture().Customize(new AutoMoqCustomization());
        fixture.Inject<TimeProvider>(_clock);
        fixture.Inject<ILogger>(LogManager.CreateNullLogger());
        _inner = fixture.Freeze<Mock<TokenCredential>>();
        _inner
            .Setup(x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Token(_clock.GetUtcNow().AddHours(1)));
        _sut = fixture.Create<CachingTokenCredential>();
    }

    [Test]
    public async Task GetTokenAsync_SecondCallWithinLifetime_CallsInnerOnce()
    {
        // Act
        var first = await _sut.GetTokenAsync(FoundryScope, CancellationToken.None);
        _clock.Advance(TimeSpan.FromMinutes(30));
        var second = await _sut.GetTokenAsync(FoundryScope, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(second.Token, Is.EqualTo(first.Token));
            _inner.Verify(x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()), Times.Once);
        });
    }

    [Test]
    public async Task GetTokenAsync_ConcurrentCallers_CallsInnerOnce()
    {
        // Arrange — the inner fetch hangs until released, like a slow `az` start.
        var release = new TaskCompletionSource<AccessToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        _inner
            .Setup(x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
            .Returns(() => new ValueTask<AccessToken>(release.Task));

        // Act
        var callers = Enumerable.Range(0, 20)
            .Select(_ => _sut.GetTokenAsync(FoundryScope, CancellationToken.None).AsTask())
            .ToArray();
        release.SetResult(Token(_clock.GetUtcNow().AddHours(1)));
        var tokens = await Task.WhenAll(callers);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(tokens.Select(t => t.Token).Distinct().Count(), Is.EqualTo(1));
            _inner.Verify(x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()), Times.Once);
        });
    }

    [Test]
    public async Task GetTokenAsync_TokenNearExpiry_Refreshes()
    {
        // Arrange
        await _sut.GetTokenAsync(FoundryScope, CancellationToken.None);

        // Act — inside the refresh margin.
        _clock.Advance(TimeSpan.FromMinutes(56));
        await _sut.GetTokenAsync(FoundryScope, CancellationToken.None);

        // Assert
        _inner.Verify(x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Test]
    public async Task GetTokenAsync_PastRefreshOn_Refreshes()
    {
        // Arrange — the credential asks to be refreshed early.
        var now = _clock.GetUtcNow();
        _inner
            .SetupSequence(x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Token(now.AddHours(1), refreshOn: now.AddMinutes(10)))
            .ReturnsAsync(Token(now.AddHours(2)));
        await _sut.GetTokenAsync(FoundryScope, CancellationToken.None);

        // Act
        _clock.Advance(TimeSpan.FromMinutes(11));
        await _sut.GetTokenAsync(FoundryScope, CancellationToken.None);

        // Assert
        _inner.Verify(x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Test]
    public async Task GetTokenAsync_DifferentScopes_CachedSeparately()
    {
        // Arrange
        var other = new TokenRequestContext(new[] { "https://management.azure.com/.default" });

        // Act
        await _sut.GetTokenAsync(FoundryScope, CancellationToken.None);
        await _sut.GetTokenAsync(other, CancellationToken.None);
        await _sut.GetTokenAsync(other, CancellationToken.None);

        // Assert
        _inner.Verify(x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Test]
    public async Task GetTokenAsync_InnerThrows_NotCachedAndRetriedNextCall()
    {
        // Arrange
        _inner
            .SetupSequence(x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CredentialUnavailableException("Azure CLI authentication timed out."))
            .ReturnsAsync(Token(_clock.GetUtcNow().AddHours(1)));

        // Act
        Assert.That(
            async () => await _sut.GetTokenAsync(FoundryScope, CancellationToken.None),
            Throws.TypeOf<CredentialUnavailableException>());
        var token = await _sut.GetTokenAsync(FoundryScope, CancellationToken.None);

        // Assert
        Assert.That(token.Token, Is.Not.Empty);
    }

    [Test]
    public async Task GetTokenAsync_RefreshFailsButCurrentTokenValid_ReturnsCurrentToken()
    {
        // Arrange
        var now = _clock.GetUtcNow();
        var current = Token(now.AddHours(1));
        _inner
            .SetupSequence(x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(current)
            .ThrowsAsync(new CredentialUnavailableException("Azure CLI authentication timed out."));
        await _sut.GetTokenAsync(FoundryScope, CancellationToken.None);

        // Act — inside the refresh margin, but minutes still left.
        _clock.Advance(TimeSpan.FromMinutes(57));
        var token = await _sut.GetTokenAsync(FoundryScope, CancellationToken.None);

        // Assert
        Assert.That(token.Token, Is.EqualTo(current.Token));
    }

    [Test]
    public async Task GetTokenAsync_RefreshFailsAndCurrentTokenExpired_Throws()
    {
        // Arrange
        _inner
            .SetupSequence(x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Token(_clock.GetUtcNow().AddHours(1)))
            .ThrowsAsync(new CredentialUnavailableException("Please run 'az login'."));
        await _sut.GetTokenAsync(FoundryScope, CancellationToken.None);

        // Act
        _clock.Advance(TimeSpan.FromHours(2));

        // Assert
        Assert.That(
            async () => await _sut.GetTokenAsync(FoundryScope, CancellationToken.None),
            Throws.TypeOf<CredentialUnavailableException>());
    }

    [Test]
    public async Task GetTokenAsync_ClaimsChallenge_BypassesCache()
    {
        // Arrange
        await _sut.GetTokenAsync(FoundryScope, CancellationToken.None);
        var challenge = new TokenRequestContext(FoundryScope.Scopes, claims: "{\"access_token\":{}}");

        // Act
        await _sut.GetTokenAsync(challenge, CancellationToken.None);

        // Assert
        _inner.Verify(x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    private static AccessToken Token(DateTimeOffset expiresOn, DateTimeOffset? refreshOn = null) =>
        new(Guid.NewGuid().ToString("N"), expiresOn, refreshOn);
}
