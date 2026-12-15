using System.Security.Claims;
using aspire.Web.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace aspire.Web.Tests.Auth;

public class OpenIdConnectEventsHandlerTests
{
    private static readonly AuthenticationScheme Scheme = new("oidc", null, typeof(OpenIdConnectHandler));

    private readonly FakeAuthentication _auth = new();
    private readonly OpenIdConnectEventsHandler _events = new(NullLogger<OpenIdConnectEventsHandler>.Instance);
    private readonly DefaultHttpContext _http;

    public OpenIdConnectEventsHandlerTests() => _http = new DefaultHttpContext
    {
        RequestServices = new ServiceCollection().AddSingleton<IAuthenticationService>(_auth).BuildServiceProvider()
    };

    private static AuthenticationProperties PropertiesWith(string name, string value)
    {
        var properties = new AuthenticationProperties();
        properties.StoreTokens([new AuthenticationToken { Name = name, Value = value }]);
        return properties;
    }

    [Fact]
    public async Task SignIn_StartsTheIdleClock()
    {
        var properties = PropertiesWith("last_activity_utc", "old");
        var context = new TokenValidatedContext(_http, Scheme, new OpenIdConnectOptions(), new ClaimsPrincipal(), properties);

        await _events.TokenValidated(context);

        Assert.NotEqual("old", properties.GetTokenValue("last_activity_utc"));
    }

    private async Task<OpenIdConnectMessage> SignOutAsync(AuthenticationProperties properties)
    {
        var context = new RedirectContext(_http, Scheme, new OpenIdConnectOptions { ClientId = "web" }, properties)
        {
            ProtocolMessage = new OpenIdConnectMessage()
        };
        await _events.RedirectToIdentityProviderForSignOut(context);
        Assert.Equal("web", context.ProtocolMessage.ClientId);
        return context.ProtocolMessage;
    }

    [Fact]
    public async Task SignOut_SendsTheIdTokenItWasGiven()
    {
        _auth.SignInWith(("id_token", "from-cookie"));

        Assert.Equal("given", (await SignOutAsync(PropertiesWith("id_token", "given"))).IdTokenHint);
    }

    [Fact]
    public async Task SignOut_FallsBackToTheCookiesIdToken()
    {
        _auth.SignInWith(("id_token", "from-cookie"));

        Assert.Equal("from-cookie", (await SignOutAsync(new AuthenticationProperties())).IdTokenHint);
    }

    [Fact]
    public async Task SignOut_WorksWithoutAnIdToken() =>
        Assert.Null((await SignOutAsync(new AuthenticationProperties())).IdTokenHint);

    [Fact]
    public async Task FailedCallback_StartsOverAtLogin()
    {
        var context = new RemoteFailureContext(_http, Scheme, new OpenIdConnectOptions(), new InvalidOperationException("Correlation failed."));

        await _events.RemoteFailure(context);

        Assert.True(context.Result!.Handled);
        Assert.Equal("/login", _http.Response.Headers.Location);
    }
}
