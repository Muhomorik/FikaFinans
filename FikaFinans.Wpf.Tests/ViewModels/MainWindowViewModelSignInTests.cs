using System.Reactive.Concurrency;
using System.Reactive.Subjects;
using AutoFixture;
using AutoFixture.AutoMoq;
using AutoFixture.Kernel;
using FikaFinans.Application.YieldRaccoon;
using FikaFinans.Wpf.ViewModels;
using Moq;
using NLog;

namespace FikaFinans.Wpf.Tests.ViewModels;

/// <summary>
/// The YieldRaccoon backend sign-in in the main window's status bar. The sign-in service is a
/// mock whose state is a subject the test drives; the UI scheduler is immediate.
/// </summary>
[TestFixture]
[TestOf(typeof(MainWindowViewModel))]
public sealed class MainWindowViewModelSignInTests
{
    private const string Account = "user@example.com";

    private IFixture _fixture = null!;
    private BehaviorSubject<YieldRaccoonSignInState> _state = null!;

    [SetUp]
    public void SetUp()
    {
        _fixture = new Fixture().Customize(new AutoMoqCustomization());
        // The parameterless constructor is for the XAML designer; use the one the app uses.
        _fixture.Customize<MainWindowViewModel>(c => c.FromFactory(new MethodInvoker(new GreedyConstructorQuery())));
        _fixture.Inject<IScheduler>(ImmediateScheduler.Instance);
        _fixture.Inject(LogManager.CreateNullLogger());

        _state = new BehaviorSubject<YieldRaccoonSignInState>(new(YieldRaccoonSignInStatus.SignedOut));
        var signIn = _fixture.Freeze<Mock<IYieldRaccoonSignIn>>();
        signIn.Setup(x => x.State).Returns(_state);
        signIn.Setup(x => x.Current).Returns(() => _state.Value);
    }

    [TearDown]
    public void TearDown() => _state.Dispose();

    private MainWindowViewModel CreateSut() => _fixture.Create<MainWindowViewModel>();

    [TestCase(YieldRaccoonSignInStatus.NotConfigured, "", "", "YieldRaccoon: not configured")]
    [TestCase(YieldRaccoonSignInStatus.SignedOut, "", "", "YieldRaccoon: not signed in")]
    [TestCase(YieldRaccoonSignInStatus.SignedOut, "", "Sign-in expired, sign in again.", "YieldRaccoon: sign-in expired")]
    [TestCase(YieldRaccoonSignInStatus.SigningIn, "", "", "YieldRaccoon: signing in…")]
    [TestCase(YieldRaccoonSignInStatus.SignedIn, Account, "", "YieldRaccoon: signed in as " + Account)]
    [TestCase(YieldRaccoonSignInStatus.Failed, "", "AADSTS50011: redirect URI mismatch", "YieldRaccoon: sign-in failed")]
    public void YieldRaccoonStatusText_EachState_IsShort(YieldRaccoonSignInStatus status, string account, string message, string expected)
    {
        // Arrange
        using var sut = CreateSut();

        // Act
        _state.OnNext(new YieldRaccoonSignInState(status, account, message));

        // Assert
        Assert.That(sut.YieldRaccoonStatusText, Is.EqualTo(expected));
    }

    [Test]
    public void YieldRaccoonStatusToolTip_Failed_HasTheFullMessage()
    {
        // Arrange
        using var sut = CreateSut();

        // Act
        _state.OnNext(new YieldRaccoonSignInState(YieldRaccoonSignInStatus.Failed, Message: "AADSTS50011: redirect URI mismatch"));

        // Assert — the status bar stays short; the details are one hover away.
        Assert.That(sut.YieldRaccoonStatusToolTip, Does.Contain("AADSTS50011"));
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
        Assert.That(sut.YieldRaccoonStatusText, Is.EqualTo("YieldRaccoon: not signed in"));
    }
}
