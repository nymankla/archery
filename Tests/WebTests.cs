namespace Tests;

public class WebTests(TestAppHost host)
{
    [Fact]
    public async Task GetWebResourceRootReturnsOkStatusCode()
    {
        var ct = TestContext.Current.CancellationToken;
        await host.App.ResourceNotifications.WaitForResourceHealthyAsync("webfrontend", ct).WaitAsync(TestAppHost.DefaultTimeout, ct);

        var response = await host.App.CreateHttpClient("webfrontend").GetAsync(new Uri("/", UriKind.Relative), ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
