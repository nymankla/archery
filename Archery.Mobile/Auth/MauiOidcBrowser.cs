using System.Net;
using Duende.IdentityModel.OidcClient.Browser;
// Disambiguated: MAUI's Microsoft.Maui.ApplicationModel.IBrowser is in scope too.
using IOidcBrowser = Duende.IdentityModel.OidcClient.Browser.IBrowser;

namespace Archery.Mobile.Auth;

/// <summary>
/// Bridges OidcClient to MAUI's <see cref="WebAuthenticator"/>, which on Android opens a Chrome
/// Custom Tab. Google blocks OAuth in embedded WebViews, so the system browser is the only
/// supported option; it also means the user's existing session and password manager work.
/// </summary>
public sealed class MauiOidcBrowser : IOidcBrowser
{
    public async Task<BrowserResult> InvokeAsync(
        BrowserOptions options, CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await WebAuthenticator.Default.AuthenticateAsync(RequestFor(options), cancellationToken);
            return new BrowserResult
            {
                Response = RedirectUrl(options.EndUrl, result.Properties),
                ResultType = BrowserResultType.Success
            };
        }
        catch (OperationCanceledException)
        {
            // The user dismissed the Custom Tab (TaskCanceledException derives from this).
            return new BrowserResult { ResultType = BrowserResultType.UserCancel };
        }
        catch (Exception ex)
        {
            return new BrowserResult
            {
                ResultType = BrowserResultType.UnknownError,
                Error = ex.Message
            };
        }
    }

    private static WebAuthenticatorOptions RequestFor(BrowserOptions options) => new()
    {
        Url = new Uri(options.StartUrl),
        CallbackUrl = new Uri(options.EndUrl),
        // Avoids silently reusing a stale Keycloak SSO cookie, which otherwise makes
        // "sign in as someone else" impossible without clearing browser data.
        PrefersEphemeralWebBrowserSession = true
    };

    // WebAuthenticator hands back the parsed callback parameters; OidcClient wants the
    // original redirect URL, so reassemble it.
    private static string RedirectUrl(string endUrl, IDictionary<string, string> parameters)
    {
        var query = string.Join("&", parameters.Select(p =>
            $"{WebUtility.UrlEncode(p.Key)}={WebUtility.UrlEncode(p.Value)}"));
        return $"{endUrl}?{query}";
    }
}
