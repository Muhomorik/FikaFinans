using System.Diagnostics;

namespace FikaFinans.Infrastructure.Storage.AzureDataTables;

/// <summary>
/// Construction-time configuration for the Azure Data Tables pipeline store — the table
/// service endpoint, and nothing else. Access is keyless (<c>DefaultAzureCredential</c>),
/// so no key or connection string ever lives here. Bound from the <c>AzureTables</c>
/// section by the Function App.
/// </summary>
[DebuggerDisplay("ServiceUri = {ServiceUri}")]
public sealed record AzureTablesOptions
{
    /// <summary>
    /// The table service endpoint, <c>https://&lt;account&gt;.table.core.windows.net</c>.
    /// Null → not configured.
    /// </summary>
    public Uri? ServiceUri { get; init; }
}
