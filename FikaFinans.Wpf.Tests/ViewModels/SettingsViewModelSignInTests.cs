using System.Reactive.Concurrency;
using System.Reactive.Subjects;
using AutoFixture;
using AutoFixture.AutoMoq;
using AutoFixture.Kernel;
using FikaFinans.Application.Settings;
using FikaFinans.Application.YieldRaccoon;
using FikaFinans.Wpf.ViewModels;
using Moq;
using NLog;

namespace FikaFinans.Wpf.Tests.ViewModels;

/// <summary>
/// The YieldRaccoon backend sign-in on Settings → NAV Sync. The sign-in service is a mock whose
/// state is a subject the test drives; the UI scheduler is immediate, so updates land at once.
/// </summary>
[TestFixture]
[TestOf(typeof(SettingsViewModel))]
public sealed class SettingsViewModelSignInTests
{
    private const string Account = "user@example.com";

    private IFixture _fixture = null!;
    private BehaviorSubject<YieldRaccoonSignInState> _state = null!;
    private Mock<IYieldRaccoonSignIn> _signIn = null!;

    [SetUp]
    public void SetUp()
    {
        _fixture = new Fixture().Customize(new AutoMoqCustomization { ConfigureMembers = true });
        // The parameterless constructor is for the XAML designer; use the one the app uses.
        _fixture.Customize<SettingsViewModel>(c => c.FromFactory(new MethodInvoker(new GreedyConstructorQuery())));
        _fixture.Inject<IScheduler>(ImmediateScheduler.Instance);
        _fixture.Inject(LogManager.CreateNullLogger());
        _fixture.Inject(new YieldRaccoonSettings());
        _fixture.Freeze<Mock<IYieldRaccoonSettingsStore>>()
            .Setup(x => x.Load())
            .Returns(new YieldRaccoonSettings());

        _state = new BehaviorSubject<YieldRaccoonSignInState>(new(YieldRaccoonSignInStatus.SignedOut));
        _signIn = _fixture.Freeze<Mock<IYieldRaccoonSignIn>>();
        _signIn.Setup(x => x.State).Returns(_state);
        _signIn.Setup(x => x.Current).Returns(() => _state.Value);
        _signIn
            .Setup(x => x.SignInAsync(It.IsAny<YieldRaccoonBackendSettings>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _signIn.Setup(x => x.SignOutAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
    }

    [TearDown]
    public void TearDown() => _state.Dispose();

    private SettingsViewModel CreateSut() => _fixture.Create<SettingsViewModel>();

    [TestCase(YieldRaccoonSignInStatus.NotConfigured, "", "", "Tenant ID")]
    [TestCase(YieldRaccoonSignInStatus.SignedOut, "", "", "Not signed in")]
    [TestCase(YieldRaccoonSignInStatus.SignedOut, "", "Sign-in expired, sign in again.", "expired")]
    [TestCase(YieldRaccoonSignInStatus.SigningIn, "", "", "browser")]
    [TestCase(YieldRaccoonSignInStatus.SignedIn, Account, "", "Signed in as " + Account)]
    [TestCase(YieldRaccoonSignInStatus.Failed, "", "AADSTS50011: redirect URI mismatch", "AADSTS50011")]
    public void SignInText_EachState_DescribesIt(YieldRaccoonSignInStatus status, string account, string message, string expected)
    {
        // Arrange
        using var sut = CreateSut();

        // Act
        _state.OnNext(new YieldRaccoonSignInState(status, account, message));

        // Assert
        Assert.That(sut.YieldRaccoonSignInText, Does.Contain(expected));
    }

    [Test]
    public void IsYieldRaccoonSignedIn_FollowsTheState()
    {
        // Arrange
        using var sut = CreateSut();
        var before = sut.IsYieldRaccoonSignedIn;

        // Act
        _state.OnNext(new YieldRaccoonSignInState(YieldRaccoonSignInStatus.SignedIn, Account));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(before, Is.False);
            Assert.That(sut.IsYieldRaccoonSignedIn, Is.True);
        });
    }

    [Test]
    public async Task SignInCommand_UsesTheIdsInTheBoxes_EvenIfNotSaved()
    {
        // Arrange
        using var sut = CreateSut();
        sut.YieldRaccoonBackendUrl = " https://yr.example ";
        sut.YieldRaccoonTenantId = " 00000000-0000-0000-0000-000000000001 ";
        sut.YieldRaccoonApiClientId = "00000000-0000-0000-0000-000000000002";
        sut.YieldRaccoonClientAppId = "00000000-0000-0000-0000-000000000003";

        // Act
        await sut.SignInYieldRaccoonCommand.ExecuteAsync(null);

        // Assert
        _signIn.Verify(x => x.SignInAsync(
            new YieldRaccoonBackendSettings
            {
                BaseUrl = "https://yr.example",
                TenantId = "00000000-0000-0000-0000-000000000001",
                ApiClientId = "00000000-0000-0000-0000-000000000002",
                ClientAppId = "00000000-0000-0000-0000-000000000003",
            },
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestCase(YieldRaccoonSignInStatus.SignedOut, true)]
    [TestCase(YieldRaccoonSignInStatus.NotConfigured, true)]
    [TestCase(YieldRaccoonSignInStatus.Failed, true)]
    [TestCase(YieldRaccoonSignInStatus.SignedIn, true)]
    [TestCase(YieldRaccoonSignInStatus.SigningIn, false)]
    public void SignInCommand_CanExecute_UnlessAlreadySigningIn(YieldRaccoonSignInStatus status, bool expected)
    {
        // Arrange
        using var sut = CreateSut();

        // Act
        _state.OnNext(new YieldRaccoonSignInState(status));

        // Assert
        Assert.That(sut.SignInYieldRaccoonCommand.CanExecute(null), Is.EqualTo(expected));
    }

    [TestCase(YieldRaccoonSignInStatus.SignedIn, true)]
    [TestCase(YieldRaccoonSignInStatus.SignedOut, false)]
    [TestCase(YieldRaccoonSignInStatus.SigningIn, false)]
    public void SignOutCommand_CanExecute_OnlyWhenSignedIn(YieldRaccoonSignInStatus status, bool expected)
    {
        // Arrange
        using var sut = CreateSut();

        // Act
        _state.OnNext(new YieldRaccoonSignInState(status, Account));

        // Assert
        Assert.That(sut.SignOutYieldRaccoonCommand.CanExecute(null), Is.EqualTo(expected));
    }

    [Test]
    public async Task SignOutCommand_SignedIn_SignsOut()
    {
        // Arrange
        using var sut = CreateSut();
        _state.OnNext(new YieldRaccoonSignInState(YieldRaccoonSignInStatus.SignedIn, Account));

        // Act
        await sut.SignOutYieldRaccoonCommand.ExecuteAsync(null);

        // Assert
        _signIn.Verify(x => x.SignOutAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void Dispose_StopsFollowingTheState()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        sut.Dispose();
        _state.OnNext(new YieldRaccoonSignInState(YieldRaccoonSignInStatus.SignedIn, Account));

        // Assert
        Assert.That(sut.IsYieldRaccoonSignedIn, Is.False);
    }
}
