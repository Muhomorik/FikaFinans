using System.ClientModel;
using System.Net;
using Azure;
using Azure.Identity;

namespace FikaFinans.Infrastructure.Pipeline.Llm.Foundry;

/// <summary>
/// Tells a failure to reach the LLM apart from a bad answer from it.
/// </summary>
/// <remarks>
/// The LLM clients fall back to a default answer when the model's output is unusable — that is
/// the contract. A failure to reach the model is different: the default would be saved as if the
/// model had said it, and the fund's anchor would move past a run that never asked. Those
/// failures go up instead, so the step fails and the next signal retries the fund.
/// </remarks>
internal static class LlmFailure
{
    /// <summary>
    /// True for sign-in, network, throttling and server failures — anything where the model
    /// never answered.
    /// </summary>
    public static bool IsInfrastructure(Exception ex) => ex switch
    {
        AuthenticationFailedException => true, // CredentialUnavailableException derives from it
        ClientResultException c => IsInfrastructureStatus(c.Status),
        RequestFailedException r => IsInfrastructureStatus(r.Status),
        HttpRequestException => true,
        IOException => true,
        TimeoutException => true,
        _ => false,
    };

    /// <summary>
    /// The exception an LLM call's own timeout is turned into. Not an
    /// <see cref="OperationCanceledException"/>: the step entries treat that as shutdown and leave
    /// the fund's row in flight, where a timeout must fail it.
    /// </summary>
    public static TimeoutException Timeout(string what, string agentName, TimeSpan after) =>
        new($"{what} timed out after {after.TotalSeconds:0} s ({agentName})");

    // 0 is "no response": the transport failed before a status came back.
    private static bool IsInfrastructureStatus(int status) =>
        status is 0
            or (int)HttpStatusCode.Unauthorized
            or (int)HttpStatusCode.Forbidden
            or (int)HttpStatusCode.RequestTimeout
            or (int)HttpStatusCode.TooManyRequests
            or >= 500;
}
