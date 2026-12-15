using System.Text.Json;
using Archery.Mobile.Configuration;
using Archery.Mobile.Core.Abstractions;
using Duende.IdentityModel.Client;
using Duende.IdentityModel.OidcClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Archery.Mobile.Auth;

/// <summary>
/// Owns the Keycloak session: interactive sign-in, silent refresh, sign-out, and handing the
/// current access token to <see cref="ArcheryApiClient"/> through <see cref="IArcheryTokenProvider"/>.
/// </summary>
/// <remarks>
/// Refresh is proactive rather than a retry-on-401 inside a DelegatingHandler. Retrying a 401
/// means resending a request whose content has already been consumed, which requires cloning
/// the HttpRequestMessage — a subtle thing to get wrong in the auth path. Checking expiry before
/// each call, with a skew window, covers it without that risk.
/// </remarks>
public sealed partial class ArcheryAuthService : IAuthService, IArcheryTokenProvider, IDisposable
{
    // Matches the web app's AuthSession:RefreshMinutes, so both ends renew on the same cadence.
    private static readonly TimeSpan RefreshSkew = TimeSpan.FromMinutes(5);

    private readonly ISecureTokenStore _store;
    private readonly ILogger<ArcheryAuthService> _logger;
    private readonly OidcClient _oidc;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private string? _accessToken;
    private string? _refreshToken;
    private string? _idToken;
    private DateTimeOffset _expiresAt = DateTimeOffset.MinValue;

    public ArcheryAuthService(
        IOptions<ArcheryOptions> options,
        ISecureTokenStore store,
        ILogger<ArcheryAuthService> logger)
    {
        _store = store;
        _logger = logger;

        var keycloak = options.Value.Keycloak;

        // Discovery refuses a plain-HTTP authority by default. DiscoveryPolicy.AllowHttpOnLoopback
        // exempts localhost and 127.0.0.1, but the emulator reaches the host as 10.0.2.2, which is
        // not loopback from the device's point of view - so the relaxation has to be explicit.
        // Scoped to http authorities, which only ever occur in development; a real deployment uses
        // https and keeps the default.
        var isPlainHttp = Uri.TryCreate(keycloak.Authority, UriKind.Absolute, out var authorityUri)
            && authorityUri.Scheme == Uri.UriSchemeHttp;

        if (isPlainHttp)
        {
            LogPlainHttpAuthority(logger, keycloak.Authority);
        }

        _oidc = CreateOidcClient(keycloak, isPlainHttp);
    }

    private static OidcClient CreateOidcClient(KeycloakOptions keycloak, bool isPlainHttp) =>
        new(new OidcClientOptions
        {
            Authority = keycloak.Authority,
            Policy = new Policy
            {
                Discovery = new DiscoveryPolicy { RequireHttps = !isPlainHttp }
            },
            ClientId = keycloak.ClientId,
            // No ClientSecret: this is a public client. An APK cannot keep one.
            Scope = keycloak.Scope,
            RedirectUri = keycloak.RedirectUri,
            PostLogoutRedirectUri = keycloak.PostLogoutRedirectUri,
            Browser = new MauiOidcBrowser()
            // OidcClient defaults to authorization code with PKCE S256; the Keycloak client
            // requires S256, so this must not be overridden.
        });

    public bool IsSignedIn => _accessToken is not null;

    public string? DisplayName { get; private set; }

    public event EventHandler? SessionEnded;

    public async Task<bool> SignInAsync(CancellationToken ct = default)
    {
        var result = await _oidc.LoginAsync(new LoginRequest(), ct);

        if (result.IsError)
        {
            if (string.Equals(result.Error, "UserCancel", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            LogSignInFailed(_logger, result.Error, result.ErrorDescription);
            throw new InvalidOperationException(result.ErrorDescription ?? result.Error);
        }

        await ApplyAsync(new StoredTokens(result.AccessToken, result.RefreshToken, result.IdentityToken,
            result.AccessTokenExpiration), ct);

        DisplayName = result.User?.FindFirst("name")?.Value
            ?? result.User?.FindFirst("preferred_username")?.Value;

        return true;
    }

    public async Task<bool> TryRestoreSessionAsync(CancellationToken ct = default)
    {
        var stored = await _store.LoadAsync(ct);
        if (stored is null)
        {
            return false;
        }

        _accessToken = stored.AccessToken;
        _refreshToken = stored.RefreshToken;
        _idToken = stored.IdToken;
        _expiresAt = stored.ExpiresAt;
        DisplayName = ReadNameClaim(stored.IdToken ?? stored.AccessToken);

        // Still valid, or refreshable.
        if (_expiresAt - DateTimeOffset.UtcNow > RefreshSkew)
        {
            return true;
        }

        return await GetAccessTokenAsync(ct) is not null;
    }

    public async ValueTask<string?> GetAccessTokenAsync(CancellationToken ct = default)
    {
        // Serialised so several screens loading at once trigger at most one refresh.
        await _gate.WaitAsync(ct);
        try
        {
            if (_accessToken is not null && _expiresAt - DateTimeOffset.UtcNow > RefreshSkew)
            {
                return _accessToken;
            }

            return await RefreshTokensAsync(ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Offline, most likely. Hand back what we have and let the API call report the failure.
            LogRefreshFailed(_logger, ex);
            return _accessToken;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Swaps the refresh token for new tokens; without one, or when it is refused, the session ends.</summary>
    private async Task<string?> RefreshTokensAsync(CancellationToken ct)
    {
        if (_refreshToken is null)
        {
            if (_accessToken is not null)
            {
                await EndSessionAsync(ct);
            }

            return null;
        }

        var refreshed = await _oidc.RefreshTokenAsync(_refreshToken, cancellationToken: ct);
        if (refreshed.IsError)
        {
            LogRefreshRejected(_logger, refreshed.Error);
            await EndSessionAsync(ct);
            return null;
        }

        await ApplyAsync(new StoredTokens(refreshed.AccessToken, refreshed.RefreshToken, refreshed.IdentityToken,
            refreshed.AccessTokenExpiration), ct);

        return _accessToken;
    }

    public async Task SignOutAsync(CancellationToken ct = default)
    {
        try
        {
            if (_idToken is not null)
            {
                // Keycloak requires id_token_hint (or client_id) for RP-initiated logout, which
                // is why the id token is persisted alongside the others.
                await _oidc.LogoutAsync(new LogoutRequest { IdTokenHint = _idToken }, ct);
            }
        }
        catch (Exception ex)
        {
            // Local sign-out must succeed even if the browser round trip does not.
            LogRemoteSignOutFailed(_logger, ex);
        }
        finally
        {
            await ClearAsync(ct);
        }
    }

    private async Task ApplyAsync(StoredTokens received, CancellationToken ct)
    {
        _accessToken = received.AccessToken;
        _idToken = received.IdToken ?? _idToken;

        // Keycloak rotates refresh tokens; keep the previous one if none came back.
        _refreshToken = received.RefreshToken ?? _refreshToken;
        _expiresAt = received.ExpiresAt;

        await _store.SaveAsync(received with { RefreshToken = _refreshToken, IdToken = _idToken }, ct);
    }

    private async Task EndSessionAsync(CancellationToken ct)
    {
        await ClearAsync(ct);
        SessionEnded?.Invoke(this, EventArgs.Empty);
    }

    private async Task ClearAsync(CancellationToken ct)
    {
        _accessToken = null;
        _refreshToken = null;
        _idToken = null;
        _expiresAt = DateTimeOffset.MinValue;
        DisplayName = null;
        await _store.ClearAsync(ct);
    }

    /// <summary>Reads the display name out of a JWT payload.</summary>
    /// <remarks>
    /// Decoded by hand rather than with JwtSecurityTokenHandler, to avoid taking a dependency on
    /// System.IdentityModel.Tokens.Jwt purely for a display string. OidcClient already validated
    /// the token's signature during the exchange; this only reads a claim for the UI and never
    /// informs an authorisation decision.
    /// </remarks>
    private string? ReadNameClaim(string jwt)
    {
        try
        {
            var parts = jwt.Split('.');
            if (parts.Length < 2)
            {
                return null;
            }

            using var doc = JsonDocument.Parse(FromBase64Url(parts[1]));
            foreach (var claim in new[] { "name", "preferred_username" })
            {
                if (doc.RootElement.TryGetProperty(claim, out var value)
                    && value.ValueKind == JsonValueKind.String)
                {
                    return value.GetString();
                }
            }

            return null;
        }
        catch (Exception ex)
        {
            LogNameClaimUnreadable(_logger, ex);
            return null;
        }
    }

    /// <summary>Decodes a JWT segment: base64url, with its padding left off.</summary>
    private static byte[] FromBase64Url(string segment)
    {
        var base64 = segment.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '='));
    }

    public void Dispose() => _gate.Dispose();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Keycloak authority {Authority} is plain HTTP; discovery HTTPS enforcement is disabled. This is only valid for local development.")]
    static partial void LogPlainHttpAuthority(ILogger logger, string authority);

    [LoggerMessage(Level = LogLevel.Error, Message = "Sign-in failed: {Error} {Description}")]
    static partial void LogSignInFailed(ILogger logger, string? error, string? description);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Token refresh failed: {Error}")]
    static partial void LogRefreshRejected(ILogger logger, string? error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not refresh the access token")]
    static partial void LogRefreshFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Remote sign-out failed; clearing the local session anyway")]
    static partial void LogRemoteSignOutFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Could not read the name claim")]
    static partial void LogNameClaimUnreadable(ILogger logger, Exception exception);
}
