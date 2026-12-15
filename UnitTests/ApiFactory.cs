using System.Security.Claims;
using System.Text.Encodings.Web;
using Archery.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace UnitTests;

/// <summary>Hosts the real API in-process, with Keycloak and PostgreSQL swapped out.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private const string SchemeName = "Test";
    private const string SignedInHeader = "X-Test-Signed-In";

    private readonly string databaseName = Guid.NewGuid().ToString();

    /// <summary>A client the API treats as signed in. <see cref="WebApplicationFactory{T}.CreateClient()"/> stays anonymous.</summary>
    public HttpClient CreateSignedInClient()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(SignedInHeader, "true");
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Development skips the HTTPS redirect, which the in-memory test server has no use for.
        builder.UseEnvironment("Development");
        builder.UseSetting("Keycloak:Realm", "test");
        builder.UseSetting("Keycloak:Audience", "test");
        builder.UseSetting("ConnectionStrings:db", "Host=unused;Database=unused");

        builder.ConfigureTestServices(services =>
        {
            foreach (var descriptor in services.Where(IsDbContextRegistration).ToList())
            {
                services.Remove(descriptor);
            }

            services.AddDbContext<ArcheryDbContext>(options => options.UseInMemoryDatabase(databaseName));

            services.AddAuthentication(SchemeName).AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(SchemeName, null);
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultScheme = SchemeName;
                options.DefaultAuthenticateScheme = SchemeName;
                options.DefaultChallengeScheme = SchemeName;
            });
        });
    }

    private static bool IsDbContextRegistration(ServiceDescriptor descriptor)
        => descriptor.ServiceType == typeof(ArcheryDbContext)
            || descriptor.ServiceType.GenericTypeArguments.Contains(typeof(ArcheryDbContext));

    private sealed class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.ContainsKey(SignedInHeader))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "tester")], SchemeName);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
        }
    }
}
