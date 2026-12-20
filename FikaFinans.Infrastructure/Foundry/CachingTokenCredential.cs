using System.Collections.Concurrent;
using Azure.Core;
using NLog;

namespace FikaFinans.Infrastructure.Foundry;

/// <summary>
/// Keeps the access token an inner credential returns and hands it out until it is close to
/// expiry, so a burst of Foundry calls asks the inner credential once.
/// </summary>
/// <remarks>
/// <para>Needed because <c>AzureCliCredential</c> keeps no cache: every token starts an
/// <c>az account get-access-token</c> process. 
/// The Foundry SDKs run on System.ClientModel, not Azure.Core, so nothing in their pipelines caches for us either — Microsoft's guidance is that
/// token lifetime is then the app's job. Without this, 
/// a Raise over many funds started dozens of
/// <c>az</c> processes at once and they timed out.</para>
/// <para>Callers that arrive while a token is being fetched share that one fetch, and its
/// failure. 
/// A failure is not cached; the next caller tries again. When a refresh fails but the
/// current token still has time left, the current token is returned.</para>
/// </remarks>
public sealed class CachingTokenCredential : TokenCredential
{
    /// <summary>A token with less than this left is refreshed before it is handed out.</summary>
    internal static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(5);

    /// <summary>A token with less than this left is not handed out even when a refresh fails.</summary>
    internal static readonly TimeSpan MinimumRemaining = TimeSpan.FromSeconds(30);

    private readonly TokenCredential _inner;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public CachingTokenCredential(TokenCredential inner, TimeProvider clock, ILogger logger)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
    {
        // A claims challenge means the service rejected the token it was given: go to the source.
        if (requestContext.Claims is not null)
            return _inner.GetToken(requestContext, cancellationToken);

        return GetOrFetch(requestContext).WaitAsync(cancellationToken).GetAwaiter().GetResult();
    }

    public override async ValueTask<AccessToken> GetTokenAsync(
        TokenRequestContext requestContext, CancellationToken cancellationToken)
    {
        if (requestContext.Claims is not null)
            return await _inner.GetTokenAsync(requestContext, cancellationToken).ConfigureAwait(false);

        return await GetOrFetch(requestContext).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The cached token while it is fresh; otherwise the one fetch in flight, started if none is.</summary>
    private Task<AccessToken> GetOrFetch(TokenRequestContext context)
    {
        var entry = _entries.GetOrAdd(KeyOf(context), _ => new Entry());
        lock (entry.Lock)
        {
            if (entry.Token is { } token && IsFresh(token))
                return Task.FromResult(token);

            // Task.Run, so the fetch never completes inside this lock and leaves a finished
            // task behind as the one "in flight".
            return entry.Fetch ??= Task.Run(() => FetchAsync(entry, context));
        }
    }

    private async Task<AccessToken> FetchAsync(Entry entry, TokenRequestContext context)
    {
        try
        {
            // Not any caller's token: the fetch is shared, and one caller giving up must not
            // fail the others. The inner credential bounds its own wait (the CLI process timeout).
            var token = await _inner.GetTokenAsync(context, CancellationToken.None).ConfigureAwait(false);
            lock (entry.Lock)
            {
                entry.Token = token;
                entry.Fetch = null;
            }

            _logger.Debug("Access token fetched for {0}, expires {1:u}", string.Join(" ", context.Scopes), token.ExpiresOn);
            return token;
        }
        catch (Exception ex)
        {
            AccessToken? current;
            lock (entry.Lock)
            {
                entry.Fetch = null;
                current = entry.Token is { } t && t.ExpiresOn - _clock.GetUtcNow() > MinimumRemaining ? t : null;
            }

            if (current is not { } stillValid)
                throw;

            _logger.Warn(ex, "Access token refresh failed for {0}: using the current one, valid until {1:u}",
                string.Join(" ", context.Scopes), stillValid.ExpiresOn);
            return stillValid;
        }
    }

    private bool IsFresh(AccessToken token)
    {
        var now = _clock.GetUtcNow();
        if (token.RefreshOn is { } refreshOn && now >= refreshOn)
            return false;
        return token.ExpiresOn - now > RefreshMargin;
    }

    private static string KeyOf(TokenRequestContext context) =>
        $"{string.Join(" ", context.Scopes)}|{context.TenantId}|{context.IsCaeEnabled}";

    private sealed class Entry
    {
        public readonly object Lock = new();

        /// <summary>The last token fetched. Guarded by <see cref="Lock"/>.</summary>
        public AccessToken? Token;

        /// <summary>The fetch in flight, shared by every caller. Guarded by <see cref="Lock"/>.</summary>
        public Task<AccessToken>? Fetch;
    }
}
