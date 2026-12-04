using AutoFixture;
using AutoFixture.AutoMoq;
using FikaFinans.Infrastructure.Pipeline.Signals;
using FikaFinans.Infrastructure.YieldRaccoon;

namespace FikaFinans.Infrastructure.Tests.Pipeline.Signals;

[TestFixture]
[TestOf(typeof(YieldRaccoonBackendNavProvider))]
public sealed class YieldRaccoonBackendNavProviderTests
{
    private IFixture _fixture = null!;

    [SetUp]
    public void SetUp() => _fixture = new Fixture().Customize(new AutoMoqCustomization());

    [Test]
    public async Task GetLatestNavDatesAsync_Placeholder_ReturnsFakeSchroderFunds()
    {
        // Arrange
        var sut = _fixture.Create<YieldRaccoonBackendNavProvider>();

        // Act
        var funds = await sut.GetLatestNavDatesAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(funds, Is.Not.Empty);
            Assert.That(funds.Select(f => f.CompanyName), Is.All.EqualTo("Schroder"));
            Assert.That(funds.Select(f => f.Isin), Is.Unique);
            Assert.That(funds.Select(f => f.Name), Is.All.Not.Empty);
        });
    }

    [Test]
    public async Task GetLatestNavDatesAsync_NoBaseUrl_StillReturnsFakeFunds()
    {
        // Arrange — missing config must not break the placeholder.
        _fixture.Inject(new YieldRaccoonBackendOptions());
        var sut = _fixture.Create<YieldRaccoonBackendNavProvider>();

        // Act
        var funds = await sut.GetLatestNavDatesAsync();

        // Assert
        Assert.That(funds, Is.Not.Empty);
    }
}
