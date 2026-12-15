using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace aspire.Web.Auth;

public class TokenRefreshService(IOptions<AuthSessionOptions> options)
{
    private readonly AuthSessionOptions _options = options.Value;

    public async Task<bool> TryRefreshAsync(HttpContext httpContext)
    {
        var authResult = await httpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        if (!authResult.Succeeded || authResult.Properties is not { } properties || !IsDueForRefresh(properties))
        {
            return false;
        }

        var refreshToken = properties.GetTokenValue(OpenIdConnectParameterNames.RefreshToken);
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return false;
        }

        var payload = await RequestTokensAsync(httpContext, refreshToken);
        if (payload?.AccessToken is not { } accessToken || string.IsNullOrWhiteSpace(accessToken))
        {
            return false;
        }

        StoreTokens(properties, payload, accessToken, refreshToken);
        await httpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, authResult.Principal!, properties);
        return true;
    }

    /// <summary>
    /// Goes by the token's own expiry (stored by the OIDC middleware as expires_at), not the cookie's IssuedUtc,
    /// which every sliding-expiration renewal resets. An expiry that can't be read counts as due.
    /// </summary>
    private bool IsDueForRefresh(AuthenticationProperties properties)
        => !DateTimeOffset.TryParse(properties.GetTokenValue("expires_at"), null,
               System.Globalization.DateTimeStyles.RoundtripKind, out var tokenExpiry)
           || tokenExpiry - DateTimeOffset.UtcNow <= TimeSpan.FromMinutes(_options.RefreshMinutes);

    /// <summary>Asks Keycloak's token endpoint for new tokens; null when OIDC isn't set up or the refresh was refused.</summary>
    private static async Task<TokenResponse?> RequestTokensAsync(HttpContext httpContext, string refreshToken)
    {
        var schemeProvider = httpContext.RequestServices.GetRequiredService<IAuthenticationSchemeProvider>();
        var oidcScheme = await schemeProvider.GetSchemeAsync(OpenIdConnectDefaults.AuthenticationScheme);
        if (oidcScheme is null)
        {
            return null;
        }

        var oidcOptions = httpContext.RequestServices.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get(oidcScheme.Name);
        var configuration = await oidcOptions.ConfigurationManager!.GetConfigurationAsync(httpContext.RequestAborted);

        using var requestMessage = new HttpRequestMessage(HttpMethod.Post, configuration.TokenEndpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                [OpenIdConnectParameterNames.ClientId] = oidcOptions.ClientId!,
                [OpenIdConnectParameterNames.ClientSecret] = oidcOptions.ClientSecret!,
                [OpenIdConnectParameterNames.GrantType] = OpenIdConnectGrantTypes.RefreshToken,
                [OpenIdConnectParameterNames.RefreshToken] = refreshToken
            })
        };

        using var response = await oidcOptions.Backchannel.SendAsync(requestMessage, httpContext.RequestAborted);
        return response.IsSuccessStatusCode
            ? await response.Content.ReadFromJsonAsync<TokenResponse>(httpContext.RequestAborted)
            : null;
    }

    /// <summary>Puts the new tokens in the session; Keycloak may leave out the ID token, a new refresh token and the lifetime.</summary>
    private static void StoreTokens(AuthenticationProperties properties, TokenResponse payload, string accessToken, string refreshToken)
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddSeconds(payload.ExpiresIn > 0 ? payload.ExpiresIn : 300);

        properties.UpdateTokenValue(OpenIdConnectParameterNames.AccessToken, accessToken);
        if (!string.IsNullOrWhiteSpace(payload.IdToken))
        {
            properties.UpdateTokenValue(OpenIdConnectParameterNames.IdToken, payload.IdToken);
        }

        properties.UpdateTokenValue(OpenIdConnectParameterNames.RefreshToken,
            string.IsNullOrWhiteSpace(payload.RefreshToken) ? refreshToken : payload.RefreshToken);
        properties.UpdateTokenValue("expires_at", expiresAt.ToString("O"));
        properties.UpdateTokenValue("last_activity_utc", now.ToString("O"));
        properties.IssuedUtc = now;
        properties.ExpiresUtc = expiresAt;
    }

    private sealed class TokenResponse
    {
        [JsonPropertyName("access_token")] public string? AccessToken { get; set; }
        [JsonPropertyName("id_token")] public string? IdToken { get; set; }
        [JsonPropertyName("refresh_token")] public string? RefreshToken { get; set; }
        [JsonPropertyName("expires_in")] public int ExpiresIn { get; set; }
    }
}
