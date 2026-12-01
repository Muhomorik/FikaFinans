using System.ClientModel;
using System.ClientModel.Primitives;
using System.Text.Json;
using Azure;
using Azure.Identity;
using FikaFinans.Infrastructure.Pipeline.Llm.Foundry;

namespace FikaFinans.InfrastructureV2.Tests.Pipeline.Llm;

[TestFixture]
[TestOf(typeof(LlmFailure))]
public sealed class LlmFailureTests
{
    [TestCaseSource(nameof(NotReached))]
    public void IsInfrastructure_ModelNotReached_True(Exception ex)
    {
        // Act
        var result = LlmFailure.IsInfrastructure(ex);

        // Assert
        Assert.That(result, Is.True);
    }

    [TestCaseSource(nameof(BadAnswer))]
    public void IsInfrastructure_BadAnswerOrBug_False(Exception ex)
    {
        // Act
        var result = LlmFailure.IsInfrastructure(ex);

        // Assert
        Assert.That(result, Is.False);
    }

    [Test]
    public void Timeout_IsNotCancellation()
    {
        // Act — a step entry treats cancellation as shutdown and leaves the row in flight.
        Exception result = LlmFailure.Timeout("Adjacency LLM call", "agent-1", TimeSpan.FromMinutes(2));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.Not.InstanceOf<OperationCanceledException>());
            Assert.That(LlmFailure.IsInfrastructure(result), Is.True);
            Assert.That(result.Message, Does.Contain("120 s"));
        });
    }

    private static IEnumerable<TestCaseData> NotReached()
    {
        yield return Case(new CredentialUnavailableException("Azure CLI authentication timed out."), "az timeout");
        yield return Case(new AuthenticationFailedException("token request failed"), "auth failed");
        yield return Case(new HttpRequestException("connection reset"), "transport");
        yield return Case(new IOException("pipe broken"), "io");
        yield return Case(new TimeoutException("timed out"), "timeout");
        foreach (var status in new[] { 0, 401, 403, 408, 429, 500, 503 })
        {
            yield return Case(new RequestFailedException(status, "failed"), $"RequestFailed {status}");
            yield return Case(new ClientResultException("failed", Response(status)), $"ClientResult {status}");
        }
    }

    private static IEnumerable<TestCaseData> BadAnswer()
    {
        yield return Case(new JsonException("bad json"), "json");
        yield return Case(new InvalidOperationException("status Incomplete"), "invalid op");
        yield return Case(new OperationCanceledException(), "cancelled");
        foreach (var status in new[] { 400, 404, 422 })
        {
            yield return Case(new RequestFailedException(status, "failed"), $"RequestFailed {status}");
            yield return Case(new ClientResultException("failed", Response(status)), $"ClientResult {status}");
        }
    }

    private static TestCaseData Case(Exception ex, string name) => new TestCaseData(ex).SetArgDisplayNames(name);

    private static PipelineResponse? Response(int status) => status == 0 ? null : new StatusResponse(status);

    private sealed class StatusResponse(int status) : PipelineResponse
    {
        public override int Status => status;
        public override string ReasonPhrase => string.Empty;
        public override Stream? ContentStream { get; set; }
        public override BinaryData Content => BinaryData.Empty;
        protected override PipelineResponseHeaders HeadersCore => throw new NotSupportedException();
        public override BinaryData BufferContent(CancellationToken cancellationToken = default) => BinaryData.Empty;
        public override ValueTask<BinaryData> BufferContentAsync(CancellationToken cancellationToken = default) => new(BinaryData.Empty);
        public override void Dispose() { }
    }
}
