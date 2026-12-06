using System.Net;
using AutoFixture;
using AutoFixture.AutoMoq;
using Azure.Core;
using Azure.Identity;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Domain.Identifiers;
using FikaFinans.Infrastructure.Pipeline.Signals;
using FikaFinans.Infrastructure.Tests.YieldRaccoon;
using FikaFinans.Infrastructure.YieldRaccoon;
using NLog;

namespace FikaFinans.Infrastructure.Tests.Pipeline.Signals;

/// <summary>
/// The SUT talks to a <see cref="StubHttpMessageHandler"/> through a real <see cref="HttpClient"/>,
/// so the request it builds and the response it parses are both visible; nothing hits the network.
/// </summary>
[TestFixture]
[TestOf(typeof(YieldRaccoonBackendNavProvider))]
public sealed class YieldRaccoonBackendNavProviderTests
{
    private const string BaseUrl = "https://yr.example";

    private const string TwoFundsJson = """
        {
          "readAt": "2026-12-05T08:04:00Z",
          "funds": [
            { "isin": "LU0240877869", "name": "Fund One", "companyName": "Schroder", "navDate": "2026-11-27" },
            { "isin": "SE0000000001", "name": "Fund Two", "companyName": "Carnegie", "navDate": "2026-12-04" }
          ]
        }
        """;

    private IFixture _fixture = null!;
    private StubHttpMessageHandler? _network;
    private HttpClient? _http;

    [SetUp]
    public void SetUp()
    {
        _fixture = new Fixture().Customize(new AutoMoqCustomization());
        _fixture.Inject(LogManager.CreateNullLogger());
        _fixture.Inject(new YieldRaccoonBackendOptions { BaseUrl = BaseUrl });
    }

    [TearDown]
    public void TearDown()
    {
        _http?.Dispose();
        _network?.Dispose();
    }

    private YieldRaccoonBackendNavProvider CreateSut(StubHttpMessageHandler network)
    {
        _network = network;
        _http = new HttpClient(network);
        _fixture.Inject(_http);
        return _fixture.Create<YieldRaccoonBackendNavProvider>();
    }

    [Test]
    public async Task GetLatestNavDatesAsync_Ok_MapsEveryFund()
    {
        // Arrange
        var sut = CreateSut(new StubHttpMessageHandler(body: TwoFundsJson));

        // Act
        var funds = await sut.GetLatestNavDatesAsync();

        // Assert — navDate is a date: UTC midnight, like the SQLite reader.
        Assert.That(funds, Is.EqualTo(new[]
        {
            new FundNavInfo(new Isin("LU0240877869"), new DateTimeOffset(2026, 11, 27, 0, 0, 0, TimeSpan.Zero), "Schroder", "Fund One"),
            new FundNavInfo(new Isin("SE0000000001"), new DateTimeOffset(2026, 12, 4, 0, 0, 0, TimeSpan.Zero), "Carnegie", "Fund Two"),
        }));
    }

    [TestCase(BaseUrl)]
    [TestCase(BaseUrl + "/")]
    public async Task GetLatestNavDatesAsync_AnyBaseUrl_GetsLatestNavEndpointWithoutFilter(string baseUrl)
    {
        // Arrange — the company filter is applied on our side, so no query string.
        _fixture.Inject(new YieldRaccoonBackendOptions { BaseUrl = baseUrl });
        var network = new StubHttpMessageHandler(body: TwoFundsJson);
        var sut = CreateSut(network);

        // Act
        await sut.GetLatestNavDatesAsync();

        // Assert
        var request = network.Requests.Single();
        Assert.Multiple(() =>
        {
            Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
            Assert.That(request.RequestUri, Is.EqualTo(new Uri("https://yr.example/api/fund-nav/latest")));
        });
    }

    [Test]
    public async Task GetLatestNavDatesAsync_NoFunds_ReturnsEmpty()
    {
        // Arrange
        var sut = CreateSut(new StubHttpMessageHandler(body: """{ "readAt": "2026-12-05T08:04:00Z", "funds": [] }"""));

        // Act
        var funds = await sut.GetLatestNavDatesAsync();

        // Assert
        Assert.That(funds, Is.Empty);
    }

    [Test]
    public async Task GetLatestNavDatesAsync_NullNames_BecomeEmpty()
    {
        // Arrange
        const string json = """
            { "funds": [ { "isin": "LU0240877869", "name": null, "companyName": null, "navDate": "2026-11-27" } ] }
            """;
        var sut = CreateSut(new StubHttpMessageHandler(body: json));

        // Act
        var fund = (await sut.GetLatestNavDatesAsync()).Single();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(fund.Name, Is.Empty);
            Assert.That(fund.CompanyName, Is.Empty);
        });
    }

    [TestCase("")]
    [TestCase("  ")]
    public async Task GetLatestNavDatesAsync_NoBaseUrl_ReturnsEmptyWithoutCalling(string baseUrl)
    {
        // Arrange — not configured yet: no funds, like the SQLite reader with no path.
        _fixture.Inject(new YieldRaccoonBackendOptions { BaseUrl = baseUrl });
        var network = new StubHttpMessageHandler(body: TwoFundsJson);
        var sut = CreateSut(network);

        // Act
        var funds = await sut.GetLatestNavDatesAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(funds, Is.Empty);
            Assert.That(network.Requests, Is.Empty);
        });
    }

    [TestCase(HttpStatusCode.Unauthorized, "sign")]
    [TestCase(HttpStatusCode.Forbidden, "Funds.Read")]
    [TestCase(HttpStatusCode.ServiceUnavailable, "database")]
    [TestCase(HttpStatusCode.InternalServerError, "500")]
    public async Task GetLatestNavDatesAsync_ErrorStatus_ThrowsWithHint(HttpStatusCode status, string hint)
    {
        // Arrange
        var sut = CreateSut(new StubHttpMessageHandler(status));

        // Act & Assert
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => sut.GetLatestNavDatesAsync());
        Assert.Multiple(() =>
        {
            Assert.That(ex!.StatusCode, Is.EqualTo(status));
            Assert.That(ex.Message, Does.Contain(hint).IgnoreCase);
            Assert.That(ex.Message, Does.Contain(BaseUrl));
        });
    }

    [Test]
    public async Task GetLatestNavDatesAsync_SignInNeeded_ThrowsPointingToSettings()
    {
        // Arrange — the credential needs an interactive sign-in, which background reads never start.
        var signInNeeded = new AuthenticationRequiredException(
            "Interactive authentication is needed", new TokenRequestContext(["api://x/.default"]));
        var sut = CreateSut(new StubHttpMessageHandler(throws: signInNeeded));

        // Act & Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => sut.GetLatestNavDatesAsync());
        Assert.Multiple(() =>
        {
            Assert.That(ex!.Message, Does.Contain("Settings"));
            Assert.That(ex.InnerException, Is.SameAs(signInNeeded));
        });
    }
}
