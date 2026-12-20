using System.Reactive.Subjects;
using Azure.Core;
using Azure.Identity;
using FikaFinans.Application.Settings;
using FikaFinans.Application.YieldRaccoon;
using FikaFinans.Infrastructure.DependencyInjection;

using NLog;

namespace FikaFinans.Infrastructure.YieldRaccoon;

/// <summary>
/// The WPF sign-in to the YieldRaccoon backend: Microsoft Entra ID through the browser
/// (<see cref="InteractiveBrowserCredential"/>, public client, no secret). It is also the
/// <see cref="TokenCredential"/> the backend's HTTP client asks for tokens, so a new sign-in takes
/// effect without rebuilding anything.
/// </summary>
/// <remarks>
/// <para>
/// After a sign-in, the <see cref="AuthenticationRecord"/> (which account; not a secret) is saved
/// to <see cref="RecordFileName"/>, and the tokens go to Azure.Identity's encrypted on-disk cache.
/// On the next start both are loaded, so the user stays signed in without a browser.
/// </para>
/// <para>
/// Automatic authentication is off: only <see cref="SignInAsync"/> opens a browser. A background
/// token request that would need the user throws <see cref="AuthenticationRequiredException"/>.
/// Never logs tokens or the account name.
/// </para>
/// </remarks>
public sealed class YieldRaccoonInteractiveSignIn : TokenCredential, IYieldRaccoonSignIn, IDisposable
{
    /// <summary>The saved sign-in record, next to the other settings files.</summary>
    public const string RecordFileName = "yieldraccoon-auth.json";

    /// <summary>Name of Azure.Identity's encrypted token cache, so no other app shares it.</summary>
    public const string TokenCacheName = "FikaFinans.YieldRaccoon";

    private readonly ILogger _logger;
    private readonly string _recordPath;
    private readonly Func<InteractiveBrowserCredentialOptions, InteractiveBrowserCredential> _createCredential;
    private readonly BehaviorSubject<YieldRaccoonSignInState> _state;
    private readonly object _gate = new();

    private InteractiveBrowserCredential? _credential;

    /// <param name="logger">Logs sign-in events, never tokens or account names.</param>
    /// <param name="settings">The saved backend settings; decide "not configured" at start.</param>
    /// <param name="directory">Where <see cref="RecordFileName"/> is kept.</param>
    /// <param name="createCredential">Builds the browser credential; tests pass a fake.</param>
    public YieldRaccoonInteractiveSignIn(
        ILogger logger,
        YieldRaccoonBackendSettings settings,
        string directory,
        Func<InteractiveBrowserCredentialOptions, InteractiveBrowserCredential> createCredential)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _createCredential = createCredential ?? throw new ArgumentNullException(nameof(createCredential));
        _recordPath = Path.Combine(directory, RecordFileName);

        var record = LoadRecord();
        if (record is not null)
        {
            _credential = _createCredential(Options(record.TenantId, record.ClientId, record));
            _state = new BehaviorSubject<YieldRaccoonSignInState>(SignedIn(record));
            _logger.Info("YR backend sign-in restored from {0}", RecordFileName);
        }
        else
        {
            _state = new BehaviorSubject<YieldRaccoonSignInState>(
                MissingIds(settings).Count == 0
                    ? new YieldRaccoonSignInState(YieldRaccoonSignInStatus.SignedOut)
                    : new YieldRaccoonSignInState(YieldRaccoonSignInStatus.NotConfigured));
        }
    }

    /// <summary>The saved record's full path.</summary>
    public string RecordPath => _recordPath;

    /// <inheritdoc />
    public IObservable<YieldRaccoonSignInState> State => _state;

    /// <inheritdoc />
    public YieldRaccoonSignInState Current => _state.Value;

    /// <inheritdoc />
    public async Task SignInAsync(YieldRaccoonBackendSettings settings, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var missing = MissingIds(settings);
        if (missing.Count > 0)
        {
            Publish(new YieldRaccoonSignInState(
                YieldRaccoonSignInStatus.Failed, Message: $"Set {string.Join(", ", missing)} first."));
            return;
        }

        var before = Current;
        Publish(new YieldRaccoonSignInState(YieldRaccoonSignInStatus.SigningIn));
        _logger.Info("YR backend sign-in started");

        try
        {
            var credential = _createCredential(Options(settings.TenantId.Trim(), settings.ClientAppId.Trim(), record: null));
            var scope = YieldRaccoonSourceConfig
                .BackendOptions(new YieldRaccoonSettings { Backend = settings }, YieldRaccoonBackendCaller.User)
                .Scope;

            // Opens the browser. The record it returns is applied to this credential automatically.
            var record = await credential
                .AuthenticateAsync(new TokenRequestContext([scope]), ct)
                .ConfigureAwait(false);

            await SaveRecordAsync(record, ct).ConfigureAwait(false);
            lock (_gate)
                _credential = credential;

            Publish(SignedIn(record));
            _logger.Info("YR backend sign-in succeeded");
        }
        catch (OperationCanceledException)
        {
            Publish(before);
            _logger.Info("YR backend sign-in cancelled");
            throw;
        }
        catch (Exception ex) when (ex is AuthenticationFailedException or CredentialUnavailableException or IOException
                                       or UnauthorizedAccessException)
        {
            Publish(new YieldRaccoonSignInState(YieldRaccoonSignInStatus.Failed, Message: ex.Message));
            _logger.Warn("YR backend sign-in failed: {0}", ex.GetType().Name);
        }
    }

    /// <inheritdoc />
    public Task SignOutAsync(CancellationToken ct = default)
    {
        lock (_gate)
            _credential = null;

        if (File.Exists(_recordPath))
            File.Delete(_recordPath);

        Publish(new YieldRaccoonSignInState(YieldRaccoonSignInStatus.SignedOut));
        _logger.Info("YR backend signed out");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
    {
        var credential = CredentialOrThrow(requestContext);
        try
        {
            return credential.GetToken(requestContext, cancellationToken);
        }
        catch (AuthenticationRequiredException)
        {
            MarkExpired();
            throw;
        }
    }

    /// <inheritdoc />
    public override async ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
    {
        var credential = CredentialOrThrow(requestContext);
        try
        {
            return await credential.GetTokenAsync(requestContext, cancellationToken).ConfigureAwait(false);
        }
        catch (AuthenticationRequiredException)
        {
            MarkExpired();
            throw;
        }
    }

    /// <inheritdoc />
    public void Dispose() => _state.Dispose();

    private InteractiveBrowserCredential CredentialOrThrow(TokenRequestContext requestContext)
    {
        lock (_gate)
        {
            return _credential ?? throw new AuthenticationRequiredException(
                "Not signed in to the YieldRaccoon backend.", requestContext);
        }
    }

    private void MarkExpired()
    {
        lock (_gate)
            _credential = null;
        Publish(new YieldRaccoonSignInState(
            YieldRaccoonSignInStatus.SignedOut, Message: "Sign-in expired, sign in again."));
        _logger.Warn("YR backend sign-in expired");
    }

    private void Publish(YieldRaccoonSignInState state) => _state.OnNext(state);

    private static YieldRaccoonSignInState SignedIn(AuthenticationRecord record) =>
        new(YieldRaccoonSignInStatus.SignedIn, record.Username ?? string.Empty);

    private static InteractiveBrowserCredentialOptions Options(string tenantId, string clientId, AuthenticationRecord? record) => new()
    {
        TenantId = tenantId,
        ClientId = clientId,
        AuthenticationRecord = record,
        DisableAutomaticAuthentication = true,
        TokenCachePersistenceOptions = new TokenCachePersistenceOptions { Name = TokenCacheName },
    };

    private static List<string> MissingIds(YieldRaccoonBackendSettings settings)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(settings.TenantId)) missing.Add("Tenant ID");
        if (string.IsNullOrWhiteSpace(settings.ApiClientId)) missing.Add("API client ID");
        if (string.IsNullOrWhiteSpace(settings.ClientAppId)) missing.Add("Client app ID");
        return missing;
    }

    // A missing or unreadable record means "not signed in", never a crash at startup.
    private AuthenticationRecord? LoadRecord()
    {
        if (!File.Exists(_recordPath))
            return null;

        try
        {
            using var stream = File.OpenRead(_recordPath);
            return AuthenticationRecord.Deserialize(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException
                                       or InvalidOperationException or ArgumentException)
        {
            _logger.Warn("YR backend sign-in record unreadable ({0}); signed out", ex.GetType().Name);
            return null;
        }
    }

    private async Task SaveRecordAsync(AuthenticationRecord record, CancellationToken ct)
    {
        await using var stream = File.Create(_recordPath);
        await record.SerializeAsync(stream, ct).ConfigureAwait(false);
    }
}
