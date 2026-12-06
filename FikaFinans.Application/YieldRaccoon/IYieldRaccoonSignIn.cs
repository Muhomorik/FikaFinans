using FikaFinans.Application.Settings;

namespace FikaFinans.Application.YieldRaccoon;

/// <summary>
/// The desktop user's Microsoft Entra ID sign-in to the YieldRaccoon backend. Only
/// <see cref="SignInAsync"/> ever opens a browser; background reads use the cached sign-in
/// and fail with "sign in" when it's gone.
/// </summary>
public interface IYieldRaccoonSignIn
{
    /// <summary>The current state; a new subscriber gets the latest one first.</summary>
    IObservable<YieldRaccoonSignInState> State { get; }

    /// <summary>The latest state, for one-off reads.</summary>
    YieldRaccoonSignInState Current { get; }

    /// <summary>
    /// Signs in interactively with the given (possibly not yet saved) settings: opens the browser
    /// once, then remembers the account so later starts are silent. Failures end up in
    /// <see cref="State"/>, not as exceptions; only cancellation throws.
    /// </summary>
    Task SignInAsync(YieldRaccoonBackendSettings settings, CancellationToken ct = default);

    /// <summary>Forgets the signed-in account. Background reads then fail until the next sign-in.</summary>
    Task SignOutAsync(CancellationToken ct = default);
}
