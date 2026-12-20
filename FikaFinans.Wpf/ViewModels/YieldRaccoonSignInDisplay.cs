using FikaFinans.Application.YieldRaccoon;

namespace FikaFinans.Wpf.ViewModels;

/// <summary>How a YieldRaccoon backend sign-in state reads in the UI.</summary>
public static class YieldRaccoonSignInDisplay
{
    /// <summary>The line under the Sign in / Sign out buttons on Settings → NAV Sync.</summary>
    public static string ForSettings(YieldRaccoonSignInState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Status switch
        {
            YieldRaccoonSignInStatus.NotConfigured => "Fill in Tenant ID, API client ID and Client app ID to sign in.",
            YieldRaccoonSignInStatus.SignedOut => string.IsNullOrEmpty(state.Message)
                ? "Not signed in."
                : $"Not signed in. {state.Message}",
            YieldRaccoonSignInStatus.SigningIn => "Signing in… finish in the browser window.",
            YieldRaccoonSignInStatus.SignedIn => $"Signed in as {state.Account}",
            YieldRaccoonSignInStatus.Failed => $"Sign-in failed: {state.Message}",
            _ => string.Empty,
        };
    }

    /// <summary>The short form for the main window's status bar; details go in the tooltip.</summary>
    public static string ForStatusBar(YieldRaccoonSignInState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Status switch
        {
            YieldRaccoonSignInStatus.NotConfigured => "YieldRaccoon: not configured",
            YieldRaccoonSignInStatus.SignedOut => string.IsNullOrEmpty(state.Message)
                ? "YieldRaccoon: not signed in"
                : "YieldRaccoon: sign-in expired",
            YieldRaccoonSignInStatus.SigningIn => "YieldRaccoon: signing in…",
            YieldRaccoonSignInStatus.SignedIn => $"YieldRaccoon: signed in as {state.Account}",
            YieldRaccoonSignInStatus.Failed => "YieldRaccoon: sign-in failed",
            _ => string.Empty,
        };
    }
}
