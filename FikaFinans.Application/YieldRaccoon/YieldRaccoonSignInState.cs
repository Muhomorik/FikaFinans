using System.Diagnostics;

namespace FikaFinans.Application.YieldRaccoon;

/// <summary>Where the YieldRaccoon backend sign-in stands.</summary>
public enum YieldRaccoonSignInStatus
{
    /// <summary>Tenant ID, API client ID or client app ID is missing, so sign-in can't start.</summary>
    NotConfigured,

    /// <summary>Configured, but nobody is signed in (never, signed out, or the sign-in expired).</summary>
    SignedOut,

    /// <summary>The browser sign-in is open and waiting for the user.</summary>
    SigningIn,

    /// <summary>Signed in; tokens are fetched silently.</summary>
    SignedIn,

    /// <summary>The last sign-in attempt failed; <see cref="YieldRaccoonSignInState.Message"/> says why.</summary>
    Failed,
}

/// <summary>A sign-in state for the UI.</summary>
/// <param name="Status">Where the sign-in stands.</param>
/// <param name="Account">The signed-in account's user name; empty unless <see cref="YieldRaccoonSignInStatus.SignedIn"/>.</param>
/// <param name="Message">Why it failed or expired; empty otherwise.</param>
[DebuggerDisplay("{Status} {Account,nq}")]
public sealed record YieldRaccoonSignInState(
    YieldRaccoonSignInStatus Status,
    string Account = "",
    string Message = "");
