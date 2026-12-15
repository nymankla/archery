using System.Globalization;
using aspire.Web.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace aspire.Web.Tests.Auth;

public class CookieOidcEventsTests
{
    private readonly FakeAuthentication _auth = new();

    private async Task<CookieValidatePrincipalContext> ValidateAsync(string lastActivity)
    {
        _auth.SignInWith(("last_activity_utc", lastActivity));
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton<IAuthenticationService>(_auth).BuildServiceProvider()
        };
        const string name = CookieAuthenticationDefaults.AuthenticationScheme;
        var context = new CookieValidatePrincipalContext(http,
            new AuthenticationScheme(name, null, typeof(CookieAuthenticationHandler)),
            new CookieAuthenticationOptions(),
            new AuthenticationTicket(FakeAuthentication.User, _auth.Properties!, name));

        await new CookieOidcEvents(Options.Create(new AuthSessionOptions { IdleTimeoutMinutes = 20 })).ValidatePrincipal(context);
        return context;
    }

    private static string MinutesAgo(int minutes) => DateTimeOffset.UtcNow.AddMinutes(-minutes).ToString("O");

    [Fact]
    public async Task ActiveSession_IsRenewedAndItsActivityUpdated()
    {
        var context = await ValidateAsync(MinutesAgo(10));

        Assert.NotNull(context.Principal);
        Assert.True(context.ShouldRenew);
        var activity = DateTimeOffset.Parse(context.Properties.GetTokenValue("last_activity_utc")!, CultureInfo.InvariantCulture);
        Assert.InRange(DateTimeOffset.UtcNow - activity, TimeSpan.Zero, TimeSpan.FromMinutes(1));
        Assert.Null(_auth.SignedOutScheme);
    }

    [Fact]
    public async Task IdleSession_IsRejectedAndSignedOut()
    {
        var context = await ValidateAsync(MinutesAgo(21));

        Assert.Null(context.Principal);
        Assert.False(context.ShouldRenew);
        Assert.Equal(CookieAuthenticationDefaults.AuthenticationScheme, _auth.SignedOutScheme);
    }

    [Fact]
    public async Task UnreadableActivity_CountsAsActive() => Assert.NotNull((await ValidateAsync("not a date")).Principal);
}
