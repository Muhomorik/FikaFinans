namespace FikaFinans.Infrastructure.DependencyInjection;

/// <summary>Where the pipeline's own tables (IsinProgress, …) live. Set once per host.</summary>
public enum PipelineStore
{
    /// <summary>Local bank SQLite file (or EF in-memory, per Settings). WPF.</summary>
    Sqlite,

    /// <summary>Azure Data Tables in the backend's storage account. Function App.</summary>
    AzureDataTables,
}
