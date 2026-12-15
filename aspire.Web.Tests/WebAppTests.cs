using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace aspire.Web.Tests;

/// <summary>The app as a browser meets it: who gets in, and what the login endpoints answer.</summary>
public sealed class WebAppTests : IDisposable
{
    private readonly WebFactory _web = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _web.Dispose();

    [Theory]
    [InlineData("/")]
    [InlineData("/members")]
    [InlineData("/fees")]
    public async Task SignedOut_PagesSendYouToKeycloak(string page)
    {
        var response = await _web.CreateBrowser().GetAsync(page, Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("https://keycloak.test/auth?client_id=archeryweb", response.Headers.Location!.AbsoluteUri, StringComparison.Ordinal);
        Assert.Empty(_web.Api.Calls);
    }

    [Theory]
    [InlineData("/auth/activity")]
    [InlineData("/auth/refresh")]
    public async Task SignedOut_SessionEndpointsAreClosed(string url)
    {
        var response = await _web.CreateBrowser().PostAsync(url, null, Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    /// <summary>Where the user ends up after signing in.</summary>
    private async Task<string?> ReturnAddressAsync(string loginUrl)
    {
        var response = await _web.CreateBrowser().GetAsync(loginUrl, Ct);
        var state = QueryHelpers.ParseQuery(response.Headers.Location!.Query)["state"].Single();
        var options = _web.Services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get(OpenIdConnectDefaults.AuthenticationScheme);
        return options.StateDataFormat.Unprotect(state)!.RedirectUri;
    }

    [Theory]
    [InlineData("/login", "/")]
    [InlineData("/login?returnUrl=%2Fmembers", "/members")]
    [InlineData("/login?returnUrl=%2Fmembers%3Fx%3D1", "/members?x=1")]
    public async Task Login_ComesBackToThePageYouWanted(string url, string returnsTo) =>
        Assert.Equal(returnsTo, await ReturnAddressAsync(url));

    // Otherwise a link to our own login page could hand the user over to somebody else's site.
    [Theory]
    [InlineData("https://evil.example/")]
    [InlineData("//evil.example/")]
    [InlineData("/\\evil.example/")]
    [InlineData("javascript:alert(1)")]
    [InlineData("")]
    public async Task Login_NeverLeavesTheApp(string returnUrl) =>
        Assert.Equal("/", await ReturnAddressAsync($"/login?returnUrl={Uri.EscapeDataString(returnUrl)}"));

    [Fact]
    public async Task SignedIn_PagesArriveWithTheirDataFetchedAsTheUser()
    {
        _web.Api.Returns("/members", new[] { new Member { FirstName = "Anna", LastName = "Berg" } });
        var browser = await _web.CreateSignedInBrowserAsync();

        var html = await browser.GetStringAsync("/members", Ct);

        Assert.Contains("Anna Berg", html, StringComparison.Ordinal);
        Assert.Equal("access-1", _web.Api.LastToken);
    }

    // The standard limits kept a page on "Loading..." for half a minute per load; reads now give up within their own.
    [Fact]
    public async Task ApiThatStalls_PageSaysSoWithinTheReadLimit()
    {
        using var web = new WebFactory();
        web.Settings["ApiClient:ReadAttemptTimeout"] = "00:00:00.5";
        web.Settings["ApiClient:ReadTotalTimeout"] = "00:00:01.2";
        web.Settings["ApiClient:ReadRetryDelay"] = "00:00:00.01";
        web.Api.Hangs("/members");
        var browser = await web.CreateSignedInBrowserAsync();

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var html = await browser.GetStringAsync("/members", Ct);

        Assert.Contains("Could not load the members. The server did not answer.", html, StringComparison.Ordinal);
        Assert.InRange(clock.Elapsed, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5));
        // Retried after each stalled attempt until the total limit cut it short.
        Assert.InRange(web.Api.Count("GET /members"), 2, 3);
    }

    [Fact]
    public async Task ApiThatRefuses_IsRetriedQuicklyBeforeThePageSaysSo()
    {
        _web.Api.IsUnreachable("/members");
        var browser = await _web.CreateSignedInBrowserAsync();

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var html = await browser.GetStringAsync("/members", Ct);

        Assert.Contains("Could not load the members. The server did not answer.", html, StringComparison.Ordinal);
        Assert.Equal(4, _web.Api.Count("GET /members"));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"Took {clock.Elapsed}.");
    }

    [Fact]
    public async Task LinkToADeletedMember_GetsAPageThatSaysSo()
    {
        var id = Guid.NewGuid();
        _web.Api.IsMissing($"/members/{id}");
        var browser = await _web.CreateSignedInBrowserAsync();

        var html = await browser.GetStringAsync($"/members/{id}", Ct);

        Assert.Contains("They may have been deleted.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Activity_KeepsTheSessionAlive()
    {
        var browser = await _web.CreateSignedInBrowserAsync();

        var response = await browser.PostAsync("/auth/activity", null, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith(".AspNetCore.Cookies=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Refresh_AnswersWithTheCurrentToken()
    {
        var browser = await _web.CreateSignedInBrowserAsync();

        var response = await browser.PostAsync("/auth/refresh", null, Ct);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("access-1", json.RootElement.GetProperty("accessToken").GetString());
    }

    [Fact]
    public async Task Logout_EndsBothTheAppsAndKeycloaksSession()
    {
        var browser = await _web.CreateSignedInBrowserAsync();

        var response = await browser.GetAsync("/logout", Ct);

        Assert.StartsWith("https://keycloak.test/logout?", response.Headers.Location!.AbsoluteUri, StringComparison.Ordinal);
        Assert.Contains("id_token_hint=id-1", response.Headers.Location.Query, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, (await browser.GetAsync("/members", Ct)).StatusCode);
    }

    [Fact]
    public async Task Logout_WhenSignedOutStillReachesKeycloak()
    {
        var response = await _web.CreateBrowser().GetAsync("/logout", Ct);

        Assert.StartsWith("https://keycloak.test/logout?", response.Headers.Location!.AbsoluteUri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("AuthSession:RefreshMinutes", "0", "AuthSession:RefreshMinutes must be greater than 0.")]
    [InlineData("AuthSession:IdleTimeoutMinutes", "0", "AuthSession:IdleTimeoutMinutes must be greater than 0.")]
    [InlineData("AuthSession:CookieExpirationMinutes", "20", "AuthSession:CookieExpirationMinutes must be greater than AuthSession:IdleTimeoutMinutes.")]
    public void BadConfiguration_StopsTheAppFromStarting(string key, string value, string message)
    {
        using var broken = _web.WithWebHostBuilder(builder => builder.UseSetting(key, value));

        var failure = Assert.ThrowsAny<Exception>(() => broken.CreateClient());

        Assert.Contains(message, failure.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Keycloak:ClientId", "Keycloak:Realm is required.")]
    [InlineData("Keycloak:Realm", "Keycloak:ClientId is required.")]
    public void MissingKeycloakSetting_StopsTheAppFromStarting(string onlySetting, string message)
    {
        // An empty folder has no appsettings.json to supply the other one.
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var broken = _web.WithWebHostBuilder(builder => builder.UseContentRoot(folder.FullName).UseSetting(onlySetting, "x"));

            var failure = Assert.ThrowsAny<Exception>(() => broken.CreateClient());

            Assert.Contains(message, failure.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
