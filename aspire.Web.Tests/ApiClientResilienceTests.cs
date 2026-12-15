using Microsoft.Extensions.Http.Resilience;
using Polly;
using Polly.Timeout;

namespace aspire.Web.Tests;

public class ApiClientResilienceTests
{
    private static async Task<TimeSpan> Timeout(HttpTimeoutStrategyOptions options, HttpMethod method)
    {
        var context = ResilienceContextPool.Shared.Get();
        context.SetRequestMessage(new HttpRequestMessage(method, "https://apiservice/members"));
        return await options.TimeoutGenerator!(new TimeoutGeneratorArguments(context));
    }

    [Fact]
    public async Task Reads_GetShortLimitsAndQuickRetries()
    {
        var options = new HttpStandardResilienceOptions();

        new ApiClientResilience().ApplyTo(options);

        Assert.Equal(TimeSpan.FromSeconds(3), await Timeout(options.AttemptTimeout, HttpMethod.Get));
        Assert.Equal(TimeSpan.FromSeconds(7), await Timeout(options.TotalRequestTimeout, HttpMethod.Get));
        Assert.Equal(TimeSpan.FromMilliseconds(250), options.Retry.Delay);
    }

    // An import or a save may take longer than a page load should wait.
    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task Changes_KeepTheStandardLimits(string method)
    {
        var options = new HttpStandardResilienceOptions();
        var attempt = options.AttemptTimeout.Timeout;
        var total = options.TotalRequestTimeout.Timeout;

        new ApiClientResilience().ApplyTo(options);

        Assert.Equal(attempt, await Timeout(options.AttemptTimeout, new HttpMethod(method)));
        Assert.Equal(total, await Timeout(options.TotalRequestTimeout, new HttpMethod(method)));
    }
}
