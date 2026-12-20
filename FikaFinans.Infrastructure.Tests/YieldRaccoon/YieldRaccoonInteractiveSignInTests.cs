using System.Text;
using Azure.Core;
using Azure.Identity;
using FikaFinans.Application.Settings;
using FikaFinans.Application.YieldRaccoon;
using FikaFinans.Infrastructure.YieldRaccoon;
using Moq;
using NLog;

namespace FikaFinans.Infrastructure.Tests.YieldRaccoon;

/// <summary>
/// The SUT works on a real folder (a fresh temp directory per test) and takes a credential
/// factory, so it is built with <c>new</c>. The factory hands out a mocked
/// <see cref="InteractiveBrowserCredential"/>: no browser ever opens.
/// </summary>
[TestFixture]
[TestOf(typeof(YieldRaccoonInteractiveSignIn))]
public sealed class YieldRaccoonInteractiveSignInTests
{
    private const string TenantId = "00000000-0000-0000-0000-000000000001";
    private const string ApiClientId = "00000000-0000-0000-0000-000000000002";
    private const string ClientAppId = "00000000-0000-0000-0000-000000000003";
    private const string Account = "user@example.com";
    private const string DelegatedScope = "api://" + ApiClientId + "/Funds.Read.Delegated";

    private static readonly YieldRaccoonBackendSettings Configured = new()
    {
        BaseUrl = "https://yr.example",
        TenantId = TenantId,
        ApiClientId = ApiClientId,
        ClientAppId = ClientAppId,
    };

    private string _dir = null!;
    private Mock<InteractiveBrowserCredential> _browser = null!;
    private List<InteractiveBrowserCredentialOptions> _created = null!;

    [SetUp]
    public void SetUp()
    {
        _dir = Path.Combine(Path.GetTempPath(), "fikafinans-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _browser = new Mock<InteractiveBrowserCredential>();
        _browser
            .Setup(x => x.AuthenticateAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Record);
        _created = [];
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_dir, recursive: true);

    private string RecordPath => Path.Combine(_dir, YieldRaccoonInteractiveSignIn.RecordFileName);

    private YieldRaccoonInteractiveSignIn CreateSut(YieldRaccoonBackendSettings? settings = null) => new(
        LogManager.CreateNullLogger(),
        settings ?? Configured,
        _dir,
        options =>
        {
            _created.Add(options);
            return _browser.Object;
        });

    // What Entra hands back after a sign-in: which account, not a secret.
    private static AuthenticationRecord Record()
    {
        var json = $$"""
            {
              "username": "{{Account}}",
              "authority": "login.microsoftonline.com",
              "homeAccountId": "00000000-0000-0000-0000-00000000000a.{{TenantId}}",
              "tenantId": "{{TenantId}}",
              "clientId": "{{ClientAppId}}",
              "version": "1.0"
            }
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return AuthenticationRecord.Deserialize(stream);
    }

    private void WriteRecordFile()
    {
        using var stream = File.Create(RecordPath);
        Record().Serialize(stream);
    }

    private static TokenRequestContext Scope() => new([DelegatedScope]);

    [Test]
    public void New_NoRecordAndSettingsComplete_IsSignedOut()
    {
        // Act
        using var sut = CreateSut();

        // Assert
        Assert.That(sut.Current.Status, Is.EqualTo(YieldRaccoonSignInStatus.SignedOut));
    }

    [TestCase("", ApiClientId, ClientAppId)]
    [TestCase(TenantId, "", ClientAppId)]
    [TestCase(TenantId, ApiClientId, " ")]
    public void New_AnIdMissing_IsNotConfigured(string tenantId, string apiClientId, string clientAppId)
    {
        // Act
        using var sut = CreateSut(Configured with { TenantId = tenantId, ApiClientId = apiClientId, ClientAppId = clientAppId });

        // Assert
        Assert.That(sut.Current.Status, Is.EqualTo(YieldRaccoonSignInStatus.NotConfigured));
    }

    [Test]
    public void New_SavedRecord_IsSignedInSilentlyAsThatAccount()
    {
        // Arrange
        WriteRecordFile();

        // Act
        using var sut = CreateSut();

        // Assert — the credential is rebuilt from the record and never prompts by itself.
        var options = _created.Single();
        Assert.Multiple(() =>
        {
            Assert.That(sut.Current, Is.EqualTo(new YieldRaccoonSignInState(YieldRaccoonSignInStatus.SignedIn, Account)));
            Assert.That(options.AuthenticationRecord?.Username, Is.EqualTo(Account));
            Assert.That(options.TenantId, Is.EqualTo(TenantId));
            Assert.That(options.ClientId, Is.EqualTo(ClientAppId));
            Assert.That(options.DisableAutomaticAuthentication, Is.True);
            Assert.That(options.TokenCachePersistenceOptions, Is.Not.Null);
        });
    }

    [Test]
    public void New_CorruptRecord_IsSignedOut()
    {
        // Arrange
        File.WriteAllText(RecordPath, "{ not a record");

        // Act
        using var sut = CreateSut();

        // Assert
        Assert.That(sut.Current.Status, Is.EqualTo(YieldRaccoonSignInStatus.SignedOut));
    }

    [Test]
    public async Task SignInAsync_Succeeds_SavesRecordAndIsSignedIn()
    {
        // Arrange
        using var sut = CreateSut();

        // Act
        await sut.SignInAsync(Configured);

        // Assert
        var options = _created.Single();
        Assert.Multiple(() =>
        {
            Assert.That(sut.Current, Is.EqualTo(new YieldRaccoonSignInState(YieldRaccoonSignInStatus.SignedIn, Account)));
            Assert.That(File.Exists(RecordPath), Is.True);
            Assert.That(options.TenantId, Is.EqualTo(TenantId));
            Assert.That(options.ClientId, Is.EqualTo(ClientAppId));
            Assert.That(options.DisableAutomaticAuthentication, Is.True);
            _browser.Verify(
                x => x.AuthenticateAsync(
                    It.Is<TokenRequestContext>(c => c.Scopes.SequenceEqual(new[] { DelegatedScope })),
                    It.IsAny<CancellationToken>()),
                Times.Once);
        });
    }

    [Test]
    public async Task SignInAsync_AnIdMissing_FailsWithoutOpeningBrowser()
    {
        // Arrange
        using var sut = CreateSut();

        // Act
        await sut.SignInAsync(Configured with { ClientAppId = "" });

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(sut.Current.Status, Is.EqualTo(YieldRaccoonSignInStatus.Failed));
            Assert.That(sut.Current.Message, Does.Contain("Client app ID"));
            Assert.That(_created, Is.Empty);
        });
    }

    [Test]
    public async Task SignInAsync_BrowserSignInFails_IsFailedAndSavesNothing()
    {
        // Arrange
        _browser
            .Setup(x => x.AuthenticateAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AuthenticationFailedException("AADSTS50011: redirect URI mismatch"));
        using var sut = CreateSut();

        // Act
        await sut.SignInAsync(Configured);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(sut.Current.Status, Is.EqualTo(YieldRaccoonSignInStatus.Failed));
            Assert.That(sut.Current.Message, Does.Contain("AADSTS50011"));
            Assert.That(File.Exists(RecordPath), Is.False);
        });
    }

    [Test]
    public async Task SignInAsync_Cancelled_ThrowsAndGoesBackToPreviousState()
    {
        // Arrange
        _browser
            .Setup(x => x.AuthenticateAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException());
        using var sut = CreateSut();

        // Act & Assert
        await Assert.ThrowsAsync<OperationCanceledException>(() => sut.SignInAsync(Configured));
        Assert.That(sut.Current.Status, Is.EqualTo(YieldRaccoonSignInStatus.SignedOut));
    }

    [Test]
    public async Task SignInAsync_WhileBrowserOpen_StateIsSigningIn()
    {
        // Arrange — the browser waits for the user until released.
        var release = new TaskCompletionSource<AuthenticationRecord>(TaskCreationOptions.RunContinuationsAsynchronously);
        _browser
            .Setup(x => x.AuthenticateAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
            .Returns(release.Task);
        using var sut = CreateSut();
        var seen = new List<YieldRaccoonSignInStatus>();
        using var subscription = sut.State.Subscribe(s => seen.Add(s.Status));

        // Act
        var signIn = sut.SignInAsync(Configured);
        var whileOpen = sut.Current.Status;
        release.SetResult(Record());
        await signIn;

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(whileOpen, Is.EqualTo(YieldRaccoonSignInStatus.SigningIn));
            Assert.That(seen, Is.EqualTo(new[]
            {
                YieldRaccoonSignInStatus.SignedOut,
                YieldRaccoonSignInStatus.SigningIn,
                YieldRaccoonSignInStatus.SignedIn,
            }));
        });
    }

    [Test]
    public async Task SignOutAsync_SignedIn_DeletesRecordAndTokensStop()
    {
        // Arrange
        WriteRecordFile();
        using var sut = CreateSut();

        // Act
        await sut.SignOutAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(sut.Current.Status, Is.EqualTo(YieldRaccoonSignInStatus.SignedOut));
            Assert.That(File.Exists(RecordPath), Is.False);
        });
        await Assert.ThrowsAsync<AuthenticationRequiredException>(() => sut.GetTokenAsync(Scope(), CancellationToken.None).AsTask());
    }

    [Test]
    public async Task GetTokenAsync_SignedIn_ReturnsTokenFromBrowserCredential()
    {
        // Arrange
        WriteRecordFile();
        var token = new AccessToken("fake-access-token", DateTimeOffset.UtcNow.AddHours(1));
        _browser
            .Setup(x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(token);
        using var sut = CreateSut();

        // Act
        var result = await sut.GetTokenAsync(Scope(), CancellationToken.None);

        // Assert
        Assert.That(result.Token, Is.EqualTo("fake-access-token"));
    }

    [Test]
    public async Task GetTokenAsync_NotSignedIn_ThrowsSignInNeeded()
    {
        // Arrange
        using var sut = CreateSut();

        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationRequiredException>(() => sut.GetTokenAsync(Scope(), CancellationToken.None).AsTask());
    }

    [Test]
    public async Task GetTokenAsync_SignInExpired_IsSignedOutWithMessageAndRethrows()
    {
        // Arrange — the refresh token is gone, so the browser credential needs the user again.
        WriteRecordFile();
        _browser
            .Setup(x => x.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AuthenticationRequiredException("interaction needed", Scope()));
        using var sut = CreateSut();

        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationRequiredException>(() => sut.GetTokenAsync(Scope(), CancellationToken.None).AsTask());
        Assert.Multiple(() =>
        {
            Assert.That(sut.Current.Status, Is.EqualTo(YieldRaccoonSignInStatus.SignedOut));
            Assert.That(sut.Current.Message, Does.Contain("expired"));
        });
    }
}
