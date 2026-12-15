using aspire.Web.Tests.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace aspire.Web.Tests;

/// <summary>Hosts the real web app in-process with its own cookies and OIDC setup; only Keycloak and the API are swapped out.</summary>
public sealed class WebFactory : WebApplicationFactory<Program>
{
    private const string SignInPath = "/test/sign-in";

    public FakeApi Api { get; } = new();

    /// <summary>Configuration the app starts with on top of its own, such as shorter API limits.</summary>
    public Dictionary<string, string?> Settings { get; } = [];

    /// <summary>A browser that doesn't follow redirects, so a test can look at them.</summary>
    public HttpClient CreateBrowser() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false
    });

    public async Task<HttpClient> CreateSignedInBrowserAsync()
    {
        var browser = CreateBrowser();
        (await browser.GetAsync(SignInPath)).EnsureSuccessStatusCode();
        return browser;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            // The app keeps its keys in the project folder.
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.AddHttpClient<ArcheryApiClient>().ConfigurePrimaryHttpMessageHandler(() => Api);
            services.Configure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, options =>
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(new OpenIdConnectConfiguration
                {
                    AuthorizationEndpoint = "https://keycloak.test/auth",
                    EndSessionEndpoint = "https://keycloak.test/logout"
                }));
            services.AddSingleton<IStartupFilter, SignInFilter>();
        });
    }

    /// <summary>Adds a URL that signs in with the app's own cookie handler, in place of the round trip to Keycloak.</summary>
    private sealed class SignInFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((HttpContext context, RequestDelegate rest) =>
                context.Request.Path == SignInPath ? SignInAsync(context) : rest(context));
            next(app);
        };

        private static Task SignInAsync(HttpContext context)
        {
            var properties = new AuthenticationProperties();
            properties.StoreTokens(
            [
                new AuthenticationToken { Name = "access_token", Value = "access-1" },
                new AuthenticationToken { Name = "id_token", Value = "id-1" },
                new AuthenticationToken { Name = "last_activity_utc", Value = DateTimeOffset.UtcNow.ToString("O") }
            ]);
            return context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, FakeAuthentication.User, properties);
        }
    }
}
