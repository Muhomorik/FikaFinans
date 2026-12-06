using System.Net;

namespace FikaFinans.Infrastructure.Tests.YieldRaccoon;

/// <summary>
/// The end of an <see cref="HttpClient"/> pipeline in tests: records each request and answers
/// with a fixed response, so nothing reaches the network.
/// </summary>
internal sealed class StubHttpMessageHandler(HttpStatusCode status = HttpStatusCode.OK, string body = "")
    : HttpMessageHandler
{
    private readonly List<HttpRequestMessage> _requests = [];

    /// <summary>Every request that reached the stub, in order.</summary>
    public IReadOnlyList<HttpRequestMessage> Requests => _requests;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        _requests.Add(request);
        return Task.FromResult(new HttpResponseMessage(status)
        {
            RequestMessage = request,
            Content = new StringContent(body),
        });
    }
}
