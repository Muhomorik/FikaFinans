namespace FikaFinans.Infrastructure.DependencyInjection;

/// <summary>
/// Who calls the YieldRaccoon backend, which decides the Entra token scope. Set once per host.
/// </summary>
public enum YieldRaccoonBackendCaller
{
    /// <summary>
    /// A signed-in user (WPF): a delegated token for <c>api://{ApiClientId}/Funds.Read.Delegated</c>.
    /// </summary>
    User,

    /// <summary>
    /// The app itself, with no user (Function App, managed identity): an app-only token for
    /// <c>api://{ApiClientId}/.default</c>.
    /// </summary>
    App,
}
