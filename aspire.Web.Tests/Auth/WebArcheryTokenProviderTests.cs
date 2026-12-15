using aspire.Web.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;

namespace aspire.Web.Tests.Auth;

public class WebArcheryTokenProviderTests
{
    private sealed class AuthenticateResultFeature(AuthenticateResult result) : IAuthenticateResultFeature
    {
        public AuthenticateResult? AuthenticateResult { get; set; } = result;
    }

    private static async Task<string?> GetAsync(string? circuitToken, HttpContext? http) =>
        await new WebArcheryTokenProvider(new AccessTokenProvider { AccessToken = circuitToken }, new HttpContextAccessor { HttpContext = http })
            .GetAccessTokenAsync(TestContext.Current.CancellationToken);

    private static DefaultHttpContext RequestWithToken(string token)
    {
        var properties = new AuthenticationProperties();
        properties.StoreTokens([new AuthenticationToken { Name = "access_token", Value = token }]);
        var http = new DefaultHttpContext();
        http.Features.Set<IAuthenticateResultFeature>(new AuthenticateResultFeature(
            AuthenticateResult.Success(new AuthenticationTicket(FakeAuthentication.User, properties, "Cookies"))));
        return http;
    }

    [Fact]
    public async Task CircuitToken_Wins() => Assert.Equal("circuit", await GetAsync("circuit", RequestWithToken("request")));

    // While prerendering there is no circuit yet.
    [Fact]
    public async Task WithoutOne_TheRequestsTokenIsUsed() => Assert.Equal("request", await GetAsync(null, RequestWithToken("request")));

    [Fact]
    public async Task SignedOut_HasNoToken()
    {
        Assert.Null(await GetAsync(null, new DefaultHttpContext()));
        Assert.Null(await GetAsync(null, null));
    }
}
