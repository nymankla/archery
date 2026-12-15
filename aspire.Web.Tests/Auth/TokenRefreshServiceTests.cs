using System.Globalization;
using System.Net;
using aspire.Web.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace aspire.Web.Tests.Auth;

public sealed class TokenRefreshServiceTests : IDisposable
{
    /// <summary>Keycloak's token endpoint.</summary>
    private sealed class TokenEndpoint : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public string Json { get; set; } =
            """{"access_token":"new-access","id_token":"new-id","refresh_token":"new-refresh","expires_in":600}""";

        public List<string> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add($"{request.RequestUri} {await request.Content!.ReadAsStringAsync(cancellationToken)}");
            return new HttpResponseMessage(Status) { Content = new StringContent(Json, null, "application/json") };
        }
    }

    private readonly FakeAuthentication _auth = new();
    private readonly TokenEndpoint _endpoint = new();

    public void Dispose() => _endpoint.Dispose();

    private Task<bool> RefreshAsync(bool withOidc = true)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var authentication = services.AddAuthentication();
        if (withOidc)
        {
            authentication.AddOpenIdConnect(options =>
            {
                options.ClientId = "web";
                options.ClientSecret = "secret";
                options.Backchannel = new HttpClient(_endpoint);
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(
                    new OpenIdConnectConfiguration { TokenEndpoint = "https://keycloak/token" });
            });
        }
        services.AddSingleton<IAuthenticationService>(_auth);

        var http = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        return new TokenRefreshService(Options.Create(new AuthSessionOptions { RefreshMinutes = 5 })).TryRefreshAsync(http);
    }

    private void SignIn(int expiresInMinutes, string refreshToken = "old-refresh") => _auth.SignInWith(
        ("access_token", "old-access"), ("id_token", "old-id"), ("refresh_token", refreshToken),
        ("expires_at", DateTimeOffset.UtcNow.AddMinutes(expiresInMinutes).ToString("O")), ("last_activity_utc", "old"));

    private async Task AssertNotRefreshedAsync(bool withOidc = true)
    {
        Assert.False(await RefreshAsync(withOidc));
        Assert.Null(_auth.SignedIn);
    }

    [Fact]
    public async Task TokenAboutToExpire_IsReplaced()
    {
        SignIn(expiresInMinutes: 2);

        Assert.True(await RefreshAsync());

        Assert.Equal(
            ["https://keycloak/token client_id=web&client_secret=secret&grant_type=refresh_token&refresh_token=old-refresh"],
            _endpoint.Requests);
        var saved = _auth.SignedIn!;
        Assert.Equal(("new-access", "new-id", "new-refresh"),
            (saved.GetTokenValue("access_token"), saved.GetTokenValue("id_token"), saved.GetTokenValue("refresh_token")));
        Assert.NotEqual("old", saved.GetTokenValue("last_activity_utc"));
        AssertExpiresIn(saved, TimeSpan.FromSeconds(600));
    }

    private static void AssertExpiresIn(AuthenticationProperties saved, TimeSpan expected)
    {
        var expires = DateTimeOffset.Parse(saved.GetTokenValue("expires_at")!, CultureInfo.InvariantCulture);
        Assert.InRange(expires - DateTimeOffset.UtcNow, expected - TimeSpan.FromMinutes(1), expected);
        Assert.NotNull(saved.ExpiresUtc);
    }

    [Fact]
    public async Task MinimalAnswer_KeepsTheOtherTokensAndAssumesFiveMinutes()
    {
        SignIn(expiresInMinutes: 2);
        _endpoint.Json = """{"access_token":"new-access"}""";

        Assert.True(await RefreshAsync());

        var saved = _auth.SignedIn!;
        Assert.Equal(("old-id", "old-refresh"), (saved.GetTokenValue("id_token"), saved.GetTokenValue("refresh_token")));
        AssertExpiresIn(saved, TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task UnknownExpiry_IsRefreshed()
    {
        _auth.SignInWith(("access_token", "old-access"), ("refresh_token", "old-refresh"), ("expires_at", "not a date"));

        Assert.True(await RefreshAsync());

        Assert.Equal("new-access", _auth.SignedIn!.GetTokenValue("access_token"));
    }

    [Fact]
    public async Task FreshToken_IsLeftAlone()
    {
        SignIn(expiresInMinutes: 10);

        await AssertNotRefreshedAsync();

        Assert.Empty(_endpoint.Requests);
    }

    [Fact]
    public Task SignedOut_HasNothingToRefresh() => AssertNotRefreshedAsync();

    [Fact]
    public async Task WithoutARefreshToken_NothingIsSent()
    {
        SignIn(expiresInMinutes: 2, refreshToken: "");

        await AssertNotRefreshedAsync();

        Assert.Empty(_endpoint.Requests);
    }

    [Fact]
    public Task WithoutOidc_NothingIsRefreshed()
    {
        SignIn(expiresInMinutes: 2);
        return AssertNotRefreshedAsync(withOidc: false);
    }

    [Fact]
    public Task RefusedRefresh_KeepsTheSessionAsItWas()
    {
        SignIn(expiresInMinutes: 2);
        _endpoint.Status = HttpStatusCode.BadRequest;
        return AssertNotRefreshedAsync();
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    public Task AnswerWithoutAToken_KeepsTheSessionAsItWas(string json)
    {
        SignIn(expiresInMinutes: 2);
        _endpoint.Json = json;
        return AssertNotRefreshedAsync();
    }
}
