namespace FikaFinans.Infrastructure.Tests;

/// <summary>
/// NUnit <see cref="CategoryAttribute"/> names used in this project. Use these
/// constants instead of string literals so filters (<c>--filter TestCategory!=Integration</c>)
/// and attributes can't drift apart through typos.
/// </summary>
public static class TestCategories
{
    /// <summary>Hits a live external service (Azure). Every fixture with this category must also be <c>[Explicit]</c>.</summary>
    public const string Integration = "Integration";

    /// <summary>Talks to the Azure AI Foundry project (models, files, Code Interpreter).</summary>
    public const string Foundry = "Foundry";

    /// <summary>Noticeable spend per run (Code Interpreter sessions, multi-step model calls).</summary>
    public const string Costly = "Costly";

    /// <summary>Runs against the reduced real-data fixture in <c>TestDataSbd</c>.</summary>
    public const string Sandbox = "Sandbox";

    /// <summary>Prototype pipeline steps under <c>FundPipelineSandbox</c>.</summary>
    public const string FundPipelineSandbox = "FundPipelineSandbox";
}
