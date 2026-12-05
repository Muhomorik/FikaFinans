using AutoFixture;
using AutoFixture.AutoMoq;
using Azure.Data.Tables;
using Moq;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Storage.Bank.Entities;
using FikaFinans.Infrastructure.Storage.AzureDataTables;

namespace FikaFinans.Infrastructure.Tests.Storage.AzureDataTables;

[TestFixture]
[TestOf(typeof(AzureDataTablesIsinProgressRepository))]
public sealed class AzureDataTablesIsinProgressRepositoryTests
{
    private const string Partition = "isin-progress";

    private IFixture _fixture = null!;
    private AzureDataTablesIsinProgressRepository _sut = null!;

    [SetUp]
    public void SetUp()
    {
        _fixture = new Fixture().Customize(new AutoMoqCustomization());
        _fixture.Inject(new Mock<TableClient>().Object);
        _sut = _fixture.Create<AzureDataTablesIsinProgressRepository>();
    }

    [Test]
    public async Task GetAsync_Stub_ReturnsNull()
    {
        // Act
        var row = await _sut.GetAsync(Partition, "LU0240877869");

        // Assert
        Assert.That(row, Is.Null);
    }

    [Test]
    public async Task QueryPartitionAsync_Stub_ReturnsEmpty()
    {
        // Act
        var rows = await _sut.QueryPartitionAsync(Partition);

        // Assert
        Assert.That(rows, Is.Empty);
    }

    [Test]
    public async Task QueryPartitionStatusAsync_Stub_ReturnsEmpty()
    {
        // Act
        var rows = await _sut.QueryPartitionStatusAsync(Partition, StepId.DataLoader);

        // Assert
        Assert.That(rows, Is.Empty);
    }

    [Test]
    public async Task UpsertAsync_Stub_ThrowsNotSupported()
    {
        // Arrange
        var entity = _fixture.Create<IsinProgressEntity>();

        // Act & Assert
        await Assert.ThrowsAsync<NotSupportedException>(() => _sut.UpsertAsync(entity));
    }

    [Test]
    public async Task UpsertBatchAsync_Stub_ThrowsNotSupported()
    {
        // Arrange
        var entities = new[] { _fixture.Create<IsinProgressEntity>() };

        // Act & Assert
        await Assert.ThrowsAsync<NotSupportedException>(() => _sut.UpsertBatchAsync(Partition, entities));
    }

    [Test]
    public async Task DeleteAsync_Stub_ThrowsNotSupported()
    {
        // Act & Assert
        await Assert.ThrowsAsync<NotSupportedException>(() => _sut.DeleteAsync(Partition, "LU0240877869"));
    }
}
