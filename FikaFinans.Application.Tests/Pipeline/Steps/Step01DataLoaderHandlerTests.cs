using AutoFixture;
using AutoFixture.AutoMoq;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Agents;
using FikaFinans.Application.Pipeline.Fetch;
using FikaFinans.Application.Pipeline.Progress;
using FikaFinans.Application.Pipeline.Run;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Application.Storage.Bank;
using FikaFinans.Application.Storage.Bank.Entities;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Identifiers;
using FikaFinans.Domain.Pipeline;
using Moq;

namespace FikaFinans.Application.Tests.Pipeline.Steps;

[TestFixture]
[TestOf(typeof(Step01DataLoaderHandler))]
public sealed class Step01DataLoaderHandlerTests
{
    private static readonly NavChangeSignal Signal =
        new(new Isin("LU0000000001"), new DateTimeOffset(2026, 6, 5, 0, 0, 0, TimeSpan.Zero), new Company("TestCo"));

    private IFixture _fixture = null!;
    private Mock<IIsinProgressStore> _progress = null!;

    [SetUp]
    public void SetUp()
    {
        _fixture = new Fixture().Customize(new AutoMoqCustomization());
        _fixture.Inject(new NavSyncOptions { CompanyFilter = "TestCo" });
        _progress = _fixture.Freeze<Mock<IIsinProgressStore>>();

        _progress
            .Setup(x => x.StartStep01Async(Signal.Isin, Signal.NavDate, Signal.Company, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IsinProgressEntity { Isin = Signal.Isin.Value });
    }

    private Step01DataLoaderHandler CreateSut() => _fixture.Create<Step01DataLoaderHandler>();

    // ── FailAsync ─────────────────────────────────────────────────────

    [Test]
    public async Task FailAsync_AfterStart_FailsStep01WithErrorMessage()
    {
        // Arrange
        var sut = CreateSut();
        await sut.BeginProcessingAsync(Signal);

        // Act
        await sut.FailAsync(Signal, new InvalidOperationException("persist exploded"));

        // Assert
        _progress.Verify(x => x.FailStep01Async(
            Signal.Isin, "persist exploded", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task FailAsync_NotStarted_LeavesRowAlone()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        await sut.FailAsync(Signal, new InvalidOperationException("anything"));

        // Assert
        _progress.Verify(x => x.FailStep01Async(
            It.IsAny<Isin>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task FailAsync_StartRefused_LeavesRowAlone()
    {
        // Arrange
        _progress
            .Setup(x => x.StartStep01Async(Signal.Isin, Signal.NavDate, Signal.Company, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IsinProgressEntity?)null);
        var sut = CreateSut();
        await sut.BeginProcessingAsync(Signal);

        // Act
        await sut.FailAsync(Signal, new InvalidOperationException("anything"));

        // Assert
        _progress.Verify(x => x.FailStep01Async(
            It.IsAny<Isin>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task FailAsync_StoreThrows_DoesNotThrow()
    {
        // Arrange
        _progress
            .Setup(x => x.FailStep01Async(Signal.Isin, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("store unreachable"));
        var sut = CreateSut();
        await sut.BeginProcessingAsync(Signal);

        // Act & Assert
        await Assert.DoesNotThrowAsync(() => sut.FailAsync(Signal, new InvalidOperationException("persist exploded")));
    }

    // ── FailOrphanedRunsAsync ─────────────────────────────────────────

    private static readonly DateTimeOffset SessionStart = new(2026, 6, 6, 9, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task FailOrphanedRunsAsync_TwoOrphaned_FailsEachAtStep1AndReturnsCount()
    {
        // Arrange
        _progress
            .Setup(x => x.ListOrphanedStep01Async(SessionStart, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Row("LU0000000011"), Row("LU0000000012")]);
        var sut = CreateSut();

        // Act
        var failed = await sut.FailOrphanedRunsAsync(SessionStart);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(failed, Is.EqualTo(2));
            _progress.Verify(x => x.FailStep01Async(
                new Isin("LU0000000011"), It.Is<string>(m => m.StartsWith("Orphaned run")), It.IsAny<CancellationToken>()), Times.Once);
            _progress.Verify(x => x.FailStep01Async(
                new Isin("LU0000000012"), It.Is<string>(m => m.StartsWith("Orphaned run")), It.IsAny<CancellationToken>()), Times.Once);
        });
    }

    [Test]
    public async Task FailOrphanedRunsAsync_NoneOrphaned_ReturnsZeroAndFailsNothing()
    {
        // Arrange
        _progress
            .Setup(x => x.ListOrphanedStep01Async(SessionStart, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<IsinProgressEntity>());
        var sut = CreateSut();

        // Act
        var failed = await sut.FailOrphanedRunsAsync(SessionStart);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(failed, Is.Zero);
            _progress.Verify(x => x.FailStep01Async(
                It.IsAny<Isin>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        });
    }

    [Test]
    public async Task FailOrphanedRunsAsync_OneFailThrows_CarriesOnWithTheRest()
    {
        // Arrange — one bad row must not leave the others locked.
        _progress
            .Setup(x => x.ListOrphanedStep01Async(SessionStart, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Row("LU0000000011"), Row("LU0000000012")]);
        _progress
            .Setup(x => x.FailStep01Async(new Isin("LU0000000011"), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("store unreachable"));
        var sut = CreateSut();

        // Act
        var failed = await sut.FailOrphanedRunsAsync(SessionStart);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(failed, Is.EqualTo(1));
            _progress.Verify(x => x.FailStep01Async(
                new Isin("LU0000000012"), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        });
    }

    // ── ComputeOutputAsync ────────────────────────────────────────────

    private static readonly DateTimeOffset OlderNav = new(2026, 6, 4, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset NewestNav = new(2026, 6, 5, 0, 0, 0, TimeSpan.Zero);
    private static readonly PipelineRunId DebugRunId = new("20260605-universe-debug");

    [Test]
    public async Task ComputeOutputAsync_TwoFundsMatchCompany_JoinsOnlyThoseFunds()
    {
        // Arrange — the universe is the configured company's funds, as on NAV Sync.
        var (agent, output) = ArrangeUniverse(
            new FundNavInfo(new Isin("LU0000000021"), NewestNav, "TestCo"),
            new FundNavInfo(new Isin("LU0000000022"), OlderNav, "testco"),
            new FundNavInfo(new Isin("LU0000000023"), NewestNav, "OtherCo"));
        var sut = CreateSut();

        // Act
        var result = await sut.ComputeOutputAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.SameAs(output));
            agent.Verify(x => x.RunInMemory(
                new Company("TestCo"), IsoWeek.FromDate(NewestNav), DebugRunId,
                It.Is<IReadOnlyList<FundMetadata>>(m =>
                    m.Select(f => f.Isin.Value).OrderBy(i => i).SequenceEqual(new[] { "LU0000000021", "LU0000000022" })),
                It.IsAny<IReadOnlyDictionary<Isin, IReadOnlyList<NavBucket>>>(),
                It.IsAny<IReadOnlyDictionary<Isin, FundSnapshot>>(),
                It.IsAny<PositionsParseResult>(),
                It.IsAny<PortfolioStructure>()), Times.Once);
            _fixture.Create<Mock<IFundMetadataProvider>>().Verify(x => x.GetMetadataAsync(
                new Isin("LU0000000023"), It.IsAny<Company>(), It.IsAny<IsoWeek>(), It.IsAny<CancellationToken>()), Times.Never);
        });
    }

    [Test]
    public async Task ComputeOutputAsync_FundsOnDifferentDates_ReadsEachFundAtItsOwnWeek()
    {
        // Arrange — the same week a real run of that fund would read.
        ArrangeUniverse(
            new FundNavInfo(new Isin("LU0000000021"), NewestNav, "TestCo"),
            new FundNavInfo(new Isin("LU0000000022"), NewestNav.AddDays(-14), "TestCo"));
        var summary = _fixture.Create<Mock<IFundSummaryProvider>>();
        var sut = CreateSut();

        // Act
        await sut.ComputeOutputAsync();

        // Assert
        summary.Verify(x => x.GetNavBucketsAsync(
            new Isin("LU0000000022"), new Company("TestCo"), IsoWeek.FromDate(NewestNav.AddDays(-14)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ComputeOutputAsync_NoFundMatchesCompany_ThrowsInvalidOperationException()
    {
        // Arrange
        ArrangeUniverse(new FundNavInfo(new Isin("LU0000000023"), NewestNav, "OtherCo"));
        var sut = CreateSut();

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.ComputeOutputAsync());
    }

    [Test]
    public async Task ComputeOutputAsync_Always_NeitherStartsNorStoresNorReports()
    {
        // Arrange — a debug run must not take a fund's lock, replace what step 2 reads,
        // trigger step 2 or move a row in the view.
        ArrangeUniverse(new FundNavInfo(new Isin("LU0000000021"), NewestNav, "TestCo"));
        var signals = _fixture.Create<Mock<IPipelineSignals>>();
        var stepEvents = _fixture.Create<Mock<IStepEventPublisher>>();
        var sut = CreateSut();

        // Act
        await sut.ComputeOutputAsync();

        // Assert
        Assert.Multiple(() =>
        {
            _progress.Verify(x => x.StartStep01Async(
                It.IsAny<Isin>(), It.IsAny<DateTimeOffset>(), It.IsAny<Company>(), It.IsAny<CancellationToken>()), Times.Never);
            _progress.Verify(x => x.SaveStepOutputAsync(
                It.IsAny<Isin>(), It.IsAny<StepId>(), It.IsAny<PipelineRunId>(),
                It.IsAny<DataLoaderOutput>(), It.IsAny<CancellationToken>()), Times.Never);
            signals.Verify(x => x.PublishAsync(
                It.IsAny<Step01DoneSignal>(), It.IsAny<CancellationToken>()), Times.Never);
            stepEvents.Verify(x => x.Publish(It.IsAny<StepEvent>()), Times.Never);
        });
    }

    // ── ReadStatusAsync ───────────────────────────────────────────────

    [Test]
    public async Task ReadStatusAsync_StoreHasRows_ReturnsWhatTheStoreLists()
    {
        // Arrange — the tab reads progress through the step, never the store.
        IReadOnlyList<IsinProgressStatus> stored =
        [
            new() { Isin = "LU0000000041", State = IsinProgressState.Processing, CurrentStep = 1 },
            new() { Isin = "LU0000000042", State = IsinProgressState.Free, CurrentStep = 8 },
        ];
        _progress
            .Setup(x => x.ListStatusAsync(StepId.DataLoader, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);
        var sut = CreateSut();

        // Act
        var result = await sut.ReadStatusAsync();

        // Assert
        Assert.That(result, Is.SameAs(stored));
    }

    // ── ReadUniverseAsync ─────────────────────────────────────────────

    [Test]
    public async Task ReadUniverseAsync_FundsOfSeveralCompanies_ListsOnlyTheConfiguredCompanysFunds()
    {
        // Arrange
        ArrangeUniverse(
            new FundNavInfo(new Isin("LU0000000021"), NewestNav, "TestCo", "Fund 21"),
            new FundNavInfo(new Isin("LU0000000022"), OlderNav, "testco", "Fund 22"),
            new FundNavInfo(new Isin("LU0000000023"), NewestNav, "OtherCo", "Fund 23"));
        var sut = CreateSut();

        // Act
        var universe = await sut.ReadUniverseAsync();

        // Assert
        Assert.That(
            universe.Funds.Select(f => (f.Isin.Value, f.Name, f.LatestNavDate)).OrderBy(f => f.Value),
            Is.EqualTo(new[] { ("LU0000000021", "Fund 21", NewestNav), ("LU0000000022", "Fund 22", OlderNav) }));
    }

    [Test]
    public async Task ReadUniverseAsync_Funds_CarryTheirCompany()
    {
        // Arrange — spelled as the source spells it; the partition key lower-cases it anyway.
        ArrangeUniverse(
            new FundNavInfo(new Isin("LU0000000021"), NewestNav, "TestCo", "Fund 21"),
            new FundNavInfo(new Isin("LU0000000022"), OlderNav, "testco", "Fund 22"));
        var sut = CreateSut();

        // Act
        var universe = await sut.ReadUniverseAsync();

        // Assert
        Assert.That(
            universe.Funds.OrderBy(f => f.Isin.Value).Select(f => f.Company),
            Is.EqualTo(new[] { new Company("TestCo"), new Company("testco") }));
    }

    [Test]
    public async Task ReadUniverseAsync_FundsOnDifferentDates_WeekIsTheNewestNavDatesWeek()
    {
        // Arrange — the latest week the source has data for.
        ArrangeUniverse(
            new FundNavInfo(new Isin("LU0000000021"), NewestNav.AddDays(-14), "TestCo", "Fund 21"),
            new FundNavInfo(new Isin("LU0000000022"), NewestNav, "TestCo", "Fund 22"));
        var sut = CreateSut();

        // Act
        var universe = await sut.ReadUniverseAsync();

        // Assert
        Assert.That(universe.Week, Is.EqualTo(IsoWeek.FromDate(NewestNav)));
    }

    [Test]
    public async Task ReadUniverseAsync_MetadataForOneFundOnly_CarriesThatCategoryAndLeavesTheOtherEmpty()
    {
        // Arrange — metadata is read once for the week, not per fund.
        ArrangeUniverse(
            new FundNavInfo(new Isin("LU0000000021"), NewestNav, "TestCo", "Fund 21"),
            new FundNavInfo(new Isin("LU0000000022"), NewestNav, "TestCo", "Fund 22"));
        _fixture.Freeze<Mock<IFundMetadataProvider>>()
            .Setup(x => x.ListMetadataAsync(new Company("TestCo"), IsoWeek.FromDate(NewestNav), It.IsAny<CancellationToken>()))
            .ReturnsAsync([MakeMetadata("LU0000000021", category: "Branschfond, Energi")]);
        var sut = CreateSut();

        // Act
        var universe = await sut.ReadUniverseAsync();

        // Assert
        Assert.That(
            universe.Funds.Select(f => (f.Isin.Value, f.Category)).OrderBy(f => f.Value),
            Is.EqualTo(new[] { ("LU0000000021", "Branschfond, Energi"), ("LU0000000022", string.Empty) }));
    }

    [Test]
    public async Task ReadUniverseAsync_NoFundMatchesCompany_ReturnsNoFundsAndAnEmptyWeek()
    {
        // Arrange — an empty list is an ordinary outcome for a view, not an error.
        ArrangeUniverse(new FundNavInfo(new Isin("LU0000000023"), NewestNav, "OtherCo", "Fund 23"));
        var sut = CreateSut();

        // Act
        var universe = await sut.ReadUniverseAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(universe.Funds, Is.Empty);
            Assert.That(universe.Week, Is.EqualTo(IsoWeek.Empty));
        });
    }

    /// <summary>
    /// Freezes the seams a debug run reads: the latest NAV per fund, metadata for every fund
    /// asked about, and an agent that returns a fixed output.
    /// </summary>
    private (Mock<IDataLoaderAgent> Agent, DataLoaderOutput Output) ArrangeUniverse(params FundNavInfo[] funds)
    {
        _fixture.Freeze<Mock<ILatestNavProvider>>()
            .Setup(x => x.GetLatestNavDatesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(funds);

        _fixture.Freeze<Mock<IFundMetadataProvider>>()
            .Setup(x => x.GetMetadataAsync(It.IsAny<Isin>(), It.IsAny<Company>(), It.IsAny<IsoWeek>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Isin isin, Company _, IsoWeek _, CancellationToken _) => MakeMetadata(isin.Value));

        _fixture.Freeze<Mock<IFundSummaryProvider>>();
        _fixture.Freeze<Mock<IPipelineSignals>>();
        _fixture.Freeze<Mock<IStepEventPublisher>>();

        _fixture.Freeze<Mock<IPipelineRunIdFactory>>()
            .Setup(x => x.NewUniverseRunId(NewestNav))
            .Returns(DebugRunId);

        var output = new DataLoaderOutput
        {
            GeneratedAt = string.Empty,
            IsoWeek = IsoWeek.FromDate(NewestNav).Value,
            Family = "TestCo",
            RunId = DebugRunId,
            ConfigVersion = "1.0.0",
            Funds = Array.Empty<FundRecord>(),
            FrozenPositions = Array.Empty<FrozenPosition>(),
            DataQuality = new DataQuality(),
        };

        var agent = _fixture.Freeze<Mock<IDataLoaderAgent>>();
        agent
            .Setup(x => x.RunInMemory(
                It.IsAny<Company>(), It.IsAny<IsoWeek>(), It.IsAny<PipelineRunId>(),
                It.IsAny<IReadOnlyList<FundMetadata>>(),
                It.IsAny<IReadOnlyDictionary<Isin, IReadOnlyList<NavBucket>>>(),
                It.IsAny<IReadOnlyDictionary<Isin, FundSnapshot>>(),
                It.IsAny<PositionsParseResult>(),
                It.IsAny<PortfolioStructure>()))
            .Returns(output);

        return (agent, output);
    }

    private static FundMetadata MakeMetadata(string isin, string category = "Globalfond") => new()
    {
        Isin = isin,
        Name = $"Fund {isin}",
        CompanyName = "TestCo",
        CurrencyCode = "SEK",
        Category = category,
        FundType = "EQUITY_FUND",
        ManagedType = "ACTIVE",
        RecommendedHoldingPeriod = "FIVE_YEAR",
    };

    private static IsinProgressEntity Row(string isin) => new() { Isin = isin };
}
