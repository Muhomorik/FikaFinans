using AutoFixture;
using AutoFixture.AutoMoq;

using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Domain.Identifiers;
using FikaFinans.FunctionApp.Api;
using FikaFinans.FunctionApp.Dtos.Application;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

using Moq;

namespace FikaFinans.FunctionApp.Tests.Api;

[TestFixture]
[TestOf(typeof(NavSyncApi))]
public sealed class NavSyncApiTests
{
    private static readonly DateTimeOffset Nov27 = new(2026, 11, 27, 0, 0, 0, TimeSpan.Zero);

    private IFixture _fixture = null!;
    private Mock<INavSyncOverviewQuery> _query = null!;
    private Mock<ILogger<NavSyncApi>> _logger = null!;
    private NavSyncOverview _overview = null!;
    private NavSyncApi _sut = null!;

    [SetUp]
    public void SetUp()
    {
        _fixture = new Fixture().Customize(new AutoMoqCustomization());
        _query = _fixture.Freeze<Mock<INavSyncOverviewQuery>>();
        _logger = _fixture.Freeze<Mock<ILogger<NavSyncApi>>>();

        _overview = new NavSyncOverview(
            new DateTimeOffset(2026, 12, 3, 8, 4, 0, TimeSpan.Zero),
            "Schroder",
            [
                NavSyncOverviewFund.From(new NavSyncStatusRow(
                    new Isin("LU0240877869"), "Schroder ISF Global Smlr Coms A Acc USD", "Schroder",
                    Nov27, null, NavSyncStatusKind.New)),
            ]);
        _query.Setup(x => x.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(_overview);

        _sut = _fixture.Create<NavSyncApi>();
    }

    private static HttpRequest Request() => new DefaultHttpContext().Request;

    [Test]
    [TestOf(nameof(NavSyncApi.GetOverview))]
    public async Task GetOverview_QuerySucceeds_ReturnsOkWithDto()
    {
        // Act
        var result = await _sut.GetOverview(Request(), CancellationToken.None);

        // Assert
        Assert.That(result, Is.InstanceOf<OkObjectResult>());
        var dto = ((OkObjectResult)result).Value as NavSyncOverviewDto;
        var expected = NavSyncOverviewDto.FromOverview(_overview);
        Assert.That(dto, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(dto!.ReadAt, Is.EqualTo(expected.ReadAt));
            Assert.That(dto.CompanyFilter, Is.EqualTo(expected.CompanyFilter));
            Assert.That(dto.Counts, Is.EqualTo(expected.Counts));
            Assert.That(dto.Funds, Is.EqualTo(expected.Funds));
        });
    }

    [Test]
    [TestOf(nameof(NavSyncApi.GetOverview))]
    public async Task GetOverview_Token_PassedToQuery()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        // Act
        await _sut.GetOverview(Request(), cts.Token);

        // Assert
        _query.Verify(x => x.GetAsync(cts.Token), Times.Once);
    }

    [Test]
    [TestOf(nameof(NavSyncApi.GetOverview))]
    public async Task GetOverview_QueryThrows_Returns500()
    {
        // Arrange
        _query.Setup(x => x.GetAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("YR backend down"));

        // Act
        var result = await _sut.GetOverview(Request(), CancellationToken.None);

        // Assert
        Assert.That(result, Is.InstanceOf<StatusCodeResult>()
            .With.Property(nameof(StatusCodeResult.StatusCode)).EqualTo(StatusCodes.Status500InternalServerError));
    }

    [Test]
    [TestOf(nameof(NavSyncApi.GetOverview))]
    public async Task GetOverview_QueryThrows_LogsError()
    {
        // Arrange
        var error = new InvalidOperationException("YR backend down");
        _query.Setup(x => x.GetAsync(It.IsAny<CancellationToken>())).ThrowsAsync(error);

        // Act
        await _sut.GetOverview(Request(), CancellationToken.None);

        // Assert
        _logger.Verify(x => x.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                error,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Test]
    [TestOf(nameof(NavSyncApi.GetOverview))]
    public async Task GetOverview_RequestCancelled_Rethrows()
    {
        // Arrange — the caller went away; there's nobody to send a 500 to.
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        _query.Setup(x => x.GetAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException(cts.Token));

        // Act & Assert
        await Assert.ThrowsAsync<OperationCanceledException>(() => _sut.GetOverview(Request(), cts.Token));
    }
}
