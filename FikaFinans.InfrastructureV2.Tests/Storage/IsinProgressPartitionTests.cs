using FikaFinans.Application.Storage.Bank;
using FikaFinans.Domain.Funds;

namespace FikaFinans.InfrastructureV2.Tests.Storage;

[TestFixture]
[TestOf(typeof(IsinProgressPartition))]
public sealed class IsinProgressPartitionTests
{
    [TestCase("Schroder", "isin-progress-schroder")]
    [TestCase("JPMorgan Chase", "isin-progress-jpmorgan-chase")]
    [TestCase("State Street Global Advisors", "isin-progress-state-street-global-advisors")]
    [TestCase("BNY Mellon & Co", "isin-progress-bny-mellon-and-co")]
    [TestCase("AB/C Corp", "isin-progress-ab-c-corp")]
    [TestCase("A\\B#C?D", "isin-progress-a-b-c-d")]
    [TestCase("  Danske   Invest  ", "isin-progress-danske-invest")]
    [TestCase("Länsförsäkringar", "isin-progress-länsförsäkringar")]
    public void For_CompanyName_ReturnsSlugPartitionKey(string name, string expected)
    {
        var result = IsinProgressPartition.For(new Company(name));

        Assert.That(result, Is.EqualTo(expected));
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("///")]
    public void For_NoUsableName_ReturnsUnknownPartition(string name)
    {
        var result = IsinProgressPartition.For(new Company(name));

        Assert.That(result, Is.EqualTo("isin-progress-unknown"));
    }

    [Test]
    public void For_DefaultCompany_ReturnsUnknownPartition()
    {
        var result = IsinProgressPartition.For(default);

        Assert.That(result, Is.EqualTo("isin-progress-unknown"));
    }

    [Test]
    public void For_DifferentCasing_ReturnsSameKey()
    {
        Assert.That(
            IsinProgressPartition.For(new Company("SCHRODER")),
            Is.EqualTo(IsinProgressPartition.For(new Company("schroder"))));
    }
}
