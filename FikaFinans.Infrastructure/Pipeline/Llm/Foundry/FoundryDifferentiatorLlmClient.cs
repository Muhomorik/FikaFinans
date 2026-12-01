using FikaFinans.Application.Pipeline.Llm;
using FikaFinans.Domain.Models;

using System.ClientModel;
using System.Text;
using System.Text.Json;

using Azure;
using Azure.AI.Projects;
using Azure.AI.Projects.Agents;

using FikaFinans.Domain.Funds;

using OpenAI.Responses;

using NLog;

namespace FikaFinans.Infrastructure.Pipeline.Llm.Foundry;

/// <summary>
/// Foundry-backed differentiator writer for step 09. Mirrors FoundryFundCatalystLlmClient
/// (step 06): create an ephemeral declarative agent with the system prompt baked in,
/// fire one CreateResponseAsync, one corrective retry on invalid JSON, then delete the agent.
/// A bad answer collapses to an empty list — the agent fills in empty strings — logged here at
/// Warn. Not reaching the model (sign-in, network, timeout) throws instead, so the pass fails
/// rather than saving empty differentiators — see <see cref="LlmFailure"/>.
/// </summary>
public sealed class FoundryDifferentiatorLlmClient : IDifferentiatorLlmClient
{
    private static readonly TimeSpan RunTimeout = TimeSpan.FromMinutes(2);

    private const string SystemPrompt = """
                                        You are a fund comparison analyst. You receive a primary fund that is a buy
                                        candidate and a list of alternative funds in the same category. For each
                                        alternative, write one short sentence (≤25 words) explaining what makes the
                                        alternative different from the primary — in terms of strategy, risk/return
                                        profile, fee, or manager focus.

                                        Return ONLY a JSON array (no prose, no markdown fences):
                                        [
                                          {"isin": "...", "differentiator": "..."},
                                          ...
                                        ]

                                        One entry per alternative, in the same order they appear in the input.
                                        Use only the ISINs from the input — do not invent new ones.
                                        """;

    private const string RetryPromptPrefix = """
                                             Your previous response failed validation: {error}

                                             Re-emit valid JSON (array only, no prose, no fences). Use only the ISINs
                                             from the input alternatives. One object per alternative:
                                             [{"isin": "...", "differentiator": "..."}, ...]

                                             Original request follows:
                                             """;

    private readonly ILogger _logger;
    private readonly AIProjectClient _projectClient;
    private readonly FoundryDeploymentName _deploymentName;

    /// <param name="logger">Where the call, the answer and why a failure became an empty list are logged.</param>
    /// <param name="projectClient">The Foundry project the ephemeral agent is created in.</param>
    /// <param name="deploymentName">
    /// The Foundry deployment the agent runs on — the name the portal gave the deployment, not
    /// the model family: e.g. <c>gpt-5.4-1</c> or <c>DeepSeek-R1-0528-1</c>, see
    /// <see cref="Infrastructure.Foundry.FoundryModelIds"/>.
    /// </param>
    public FoundryDifferentiatorLlmClient(ILogger logger, AIProjectClient projectClient,
        FoundryDeploymentName deploymentName)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(projectClient);
        ArgumentException.ThrowIfNullOrWhiteSpace(deploymentName.Value, nameof(deploymentName));
        _logger = logger;
        _projectClient = projectClient;
        _deploymentName = deploymentName;
    }

    public async Task<IReadOnlyList<DifferentiatorLine>> WriteDifferentiatorsAsync(
        DifferentiatorRequest request,
        CancellationToken ct = default)
    {
        if (request.Alternatives.Count == 0)
            return Array.Empty<DifferentiatorLine>();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(RunTimeout);

        var validIsins = request.Alternatives.Select(a => a.Isin.Value).ToHashSet(StringComparer.Ordinal);
        var userPrompt = BuildUserPrompt(request.Primary, request.Alternatives);

        _logger.Debug("Differentiator LLM call — model {0}, fund {1} '{2}', {3} alternatives, timeout {4}",
            _deploymentName, request.Primary.Isin, request.Primary.Metadata.Name,
            request.Alternatives.Count, RunTimeout);

        var (agentName, agentVersion) = await CreateAgentAsync(timeoutCts.Token);
        _logger.Trace("Differentiator LLM agent created — {0} v{1}", agentName, agentVersion);
        try
        {
            var responseClient = _projectClient.ProjectOpenAIClient
                .GetProjectResponsesClientForAgent(agentName);

            var first = (await responseClient.CreateResponseAsync(userPrompt, cancellationToken: timeoutCts.Token))
                .Value;
            if (first.Status != ResponseStatus.Completed)
            {
                // No retry on an incomplete first answer, unlike step 7's client — the
                // contract's one retry is for invalid JSON.
                _logger.Warn(
                    "Differentiator LLM response not completed — {0}, status {1}: fund {2} gets no differentiators",
                    agentName, first.Status, request.Primary.Isin);
                return Array.Empty<DifferentiatorLine>();
            }

            var firstText = first.GetOutputText();
            _logger.Trace("Differentiator LLM response — {0}: {1}", agentName, firstText);

            if (TryParse(firstText, validIsins, out var parsed, out var error))
                return LogAnswer(request, parsed);

            // One corrective retry per the contract.
            _logger.Warn("Differentiator LLM answer not parsed — {0}: {1}; retrying once. Raw: {2}",
                agentName, error, firstText);

            var retryPrompt = RetryPromptPrefix.Replace("{error}", error ?? "invalid JSON")
                              + "\n" + userPrompt;
            var second = (await responseClient.CreateResponseAsync(retryPrompt, cancellationToken: timeoutCts.Token))
                .Value;
            if (second.Status != ResponseStatus.Completed)
            {
                _logger.Warn(
                    "Differentiator LLM retry not completed — {0}, status {1}: fund {2} gets no differentiators",
                    agentName, second.Status, request.Primary.Isin);
                return Array.Empty<DifferentiatorLine>();
            }

            var secondText = second.GetOutputText();
            _logger.Trace("Differentiator LLM retry response — {0}: {1}", agentName, secondText);

            if (TryParse(secondText, validIsins, out var retried, out var retryError))
                return LogAnswer(request, retried);

            _logger.Warn("Differentiator LLM retry not parsed — {0}: {1}; fund {2} gets no differentiators. Raw: {3}",
                agentName, retryError, request.Primary.Isin, secondText);
            return Array.Empty<DifferentiatorLine>();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // The model never answered: fail the step rather than save empty differentiators.
            _logger.Warn("Differentiator LLM call timed out — {0}, after {1}, fund {2}",
                agentName, RunTimeout, request.Primary.Isin);
            throw LlmFailure.Timeout("Differentiator LLM call", agentName, RunTimeout);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && LlmFailure.IsInfrastructure(ex))
        {
            _logger.Warn(ex, "Differentiator LLM not reached — {0}, fund {1}: failing the step",
                agentName, request.Primary.Isin);
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.Warn(ex, "Differentiator LLM call failed — {0}: fund {1} gets no differentiators",
                agentName, request.Primary.Isin);
            return Array.Empty<DifferentiatorLine>();
        }
        finally
        {
            await TryDeleteAgentAsync(agentName, agentVersion);
        }
    }

    private IReadOnlyList<DifferentiatorLine> LogAnswer(DifferentiatorRequest request,
        IReadOnlyList<DifferentiatorLine> lines)
    {
        // Fewer lines than alternatives means the model invented ISINs and they were dropped —
        // those alternatives end up with an empty differentiator.
        _logger.Debug("Differentiator LLM answer — fund {0}: {1} of {2} alternatives described",
            request.Primary.Isin, lines.Count, request.Alternatives.Count);
        return lines;
    }

    private static string BuildUserPrompt(FundRecord primary, IReadOnlyList<FundRecord> alternatives)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Primary fund (buy candidate):");
        sb.Append("- isin: ").AppendLine(primary.Isin.Value);
        sb.Append("- name: ").AppendLine(primary.Metadata.Name);
        sb.Append("- category: ").AppendLine(primary.Metadata.Category);
        if (primary.Metrics?.Sharpe12w is { } sharpe)
            sb.Append("- sharpe_12w: ").AppendLine(sharpe.ToString("F4"));
        sb.Append("- total_fee_pct: ").AppendLine(primary.Metadata.TotalFee.ToString("F2"));
        sb.AppendLine();
        sb.AppendLine("Alternatives (same category, ordered by sharpe descending):");
        foreach (var alt in alternatives)
        {
            sb.Append("- isin: ").Append(alt.Isin)
                .Append(" | name: ").Append(alt.Metadata.Name)
                .Append(" | sharpe_12w: ").Append(alt.Metrics?.Sharpe12w?.ToString("F4") ?? "n/a")
                .Append(" | fee: ").AppendLine(alt.Metadata.TotalFee.ToString("F2"));
        }

        sb.AppendLine();
        sb.AppendLine("Write one short differentiator per alternative vs the primary. Return JSON array.");
        return sb.ToString();
    }

    private static bool TryParse(
        string raw,
        HashSet<string> validIsins,
        out IReadOnlyList<DifferentiatorLine> result,
        out string? error)
    {
        result = Array.Empty<DifferentiatorLine>();
        error = null;
        try
        {
            var json = ExtractFirstJsonArray(raw);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                error = "root is not a JSON array";
                return false;
            }

            var list = new List<DifferentiatorLine>();
            foreach (var element in doc.RootElement.EnumerateArray())
            {
                var isin = element.TryGetProperty("isin", out var i) ? i.GetString() : null;
                var differentiator = element.TryGetProperty("differentiator", out var d) ? d.GetString() : null;

                if (string.IsNullOrEmpty(isin) || !validIsins.Contains(isin))
                    continue; // hallucinated ISIN → drop

                list.Add(new DifferentiatorLine
                {
                    Isin = isin,
                    Differentiator = differentiator ?? string.Empty,
                });
            }

            result = list;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string ExtractFirstJsonArray(string raw)
    {
        ArgumentException.ThrowIfNullOrEmpty(raw);

        var start = raw.IndexOf('[');
        if (start < 0)
            throw new InvalidOperationException("response contains no '[' — cannot extract JSON array");

        var depth = 0;
        var inString = false;
        var escaped = false;
        for (var i = start; i < raw.Length; i++)
        {
            var c = raw[i];
            if (escaped)
            {
                escaped = false;
                continue;
            }

            if (c == '\\' && inString)
            {
                escaped = true;
                continue;
            }

            if (c == '"')
            {
                inString = !inString;
                continue;
            }

            if (inString) continue;

            if (c == '[') depth++;
            else if (c == ']')
            {
                depth--;
                if (depth == 0)
                    return raw.Substring(start, i - start + 1);
            }
        }

        throw new InvalidOperationException("response has unbalanced brackets — cannot extract JSON array");
    }

    private async Task<(string Name, string Version)> CreateAgentAsync(CancellationToken ct)
    {
        var definition = new DeclarativeAgentDefinition(_deploymentName.Value)
        {
            Instructions = SystemPrompt,
        };
        var safeModel = _deploymentName.Value.Replace(".", "-").Replace("_", "-");
        var shortId = Guid.NewGuid().ToString("N").Substring(0, 16);
        var agentName = $"FikaFinans-Step9-{safeModel}-{shortId}";

        var response = await _projectClient.AgentAdministrationClient.CreateAgentVersionAsync(
            agentName,
            new ProjectsAgentVersionCreationOptions(definition),
            cancellationToken: ct);
        return (response.Value.Name, response.Value.Version);
    }

    private async Task TryDeleteAgentAsync(string agentName, string agentVersion)
    {
        try
        {
            await _projectClient.AgentAdministrationClient.DeleteAgentVersionAsync(agentName, agentVersion);
            _logger.Trace("Differentiator LLM agent deleted — {0} v{1}", agentName, agentVersion);
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
        }
        catch (ClientResultException ex) when (ex.Status == 404)
        {
        }
        catch (Exception ex)
        {
            // Best-effort cleanup; stragglers can be swept later.
            _logger.Warn(ex, "Differentiator LLM agent not deleted — {0} v{1}, left for a sweep", agentName,
                agentVersion);
        }
    }
}
