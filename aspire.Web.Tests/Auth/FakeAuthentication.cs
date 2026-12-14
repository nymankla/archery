using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;

namespace aspire.Web.Tests.Auth;

/// <summary>Stands in for the cookie handler: answers with a fixed ticket and records sign-ins and sign-outs.</summary>
public sealed class FakeAuthentication : IAuthenticationService
{
    public AuthenticationProperties? Properties { get; private set; }

    public AuthenticationProperties? SignedIn { get; private set; }

    public string? SignedOutScheme { get; private set; }

    public static ClaimsPrincipal User { get; } = new(new ClaimsIdentity([new Claim("sub", "user-1")], "Test"));

    public void SignInWith(params (string Name, string Value)[] tokens)
    {
        Properties = new AuthenticationProperties();
        Properties.StoreTokens(tokens.Select(t => new AuthenticationToken { Name = t.Name, Value = t.Value }));
    }

    public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) => Task.FromResult(Properties is null
        ? AuthenticateResult.NoResult()
        : AuthenticateResult.Success(new AuthenticationTicket(User, Properties, CookieAuthenticationDefaults.AuthenticationScheme)));

    public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
    {
        SignedIn = properties;
        return Task.CompletedTask;
    }

    public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
    {
        SignedOutScheme = scheme;
        return Task.CompletedTask;
    }

    public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => throw new NotSupportedException();

    public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => throw new NotSupportedException();
}
