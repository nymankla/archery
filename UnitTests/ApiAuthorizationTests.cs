using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace UnitTests;

public class ApiAuthorizationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // The landing page and what MapOpenApi, Scalar and the health checks add in Development.
    private static readonly string[] PublicRoutes = ["/", "/health", "/alive"];
    private static readonly string[] PublicPrefixes = ["/openapi", "/scalar"];

    private static bool IsPublic(string route)
        => PublicRoutes.Contains(route) || PublicPrefixes.Any(prefix => route.StartsWith(prefix, StringComparison.Ordinal));

    // Fails for any new route that forgets RequireAuthorization, without anyone listing it here.
    [Fact]
    public void EveryRouteRequiresAuthorizationUnlessDeliberatelyPublic()
    {
        var routes = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .ToList();

        var unprotected = routes
            .Where(e => e.Metadata.GetMetadata<IAuthorizeData>() is null)
            .Select(e => "/" + e.RoutePattern.RawText?.TrimStart('/'))
            .Where(route => !IsPublic(route))
            .ToList();

        Assert.NotEmpty(routes);
        Assert.Empty(unprotected);
    }

    [Theory]
    [InlineData("/dashboard")]
    [InlineData("/members")]
    [InlineData("/members/export?format=csv")]
    [InlineData("/membership-fees")]
    [InlineData("/competitions")]
    [InlineData("/external-participants")]
    [InlineData("/competition-results/competition/00000000-0000-0000-0000-000000000000")]
    [InlineData("/competition-participants/competition/00000000-0000-0000-0000-000000000000")]
    [InlineData("/training-attendance/dates")]
    public async Task AnAnonymousRequestGets401(string route)
    {
        var response = await factory.CreateClient().GetAsync(new Uri(route, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AnAnonymousImportGets401()
    {
        using var content = new MultipartFormDataContent();

        var response = await factory.CreateClient().PostAsync(new Uri("/members/import", UriKind.Relative), content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task TheLandingPageIsPublic()
    {
        var response = await factory.CreateClient().GetAsync(new Uri("/", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // The landing page links to /scalar/v1, which reads /openapi/v1.json.
    [Theory]
    [InlineData("/scalar/v1", "<html")]
    [InlineData("/openapi/v1.json", "/members")]
    public async Task TheApiDocumentationLoads(string route, string expected)
    {
        var body = await factory.CreateClient().GetStringAsync(new Uri(route, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Contains(expected, body, StringComparison.OrdinalIgnoreCase);
    }
}
