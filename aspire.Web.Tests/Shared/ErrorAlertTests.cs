using aspire.Web.Components.Shared;

namespace aspire.Web.Tests.Shared;

public class ErrorAlertTests : WebTest
{
    [Fact]
    public void WithoutAnError_ShowsNothing() => Assert.Empty(Render<ErrorAlert>().Markup.Trim());

    [Fact]
    public async Task Closing_ClearsTheBoundError()
    {
        ApiError? error = new(400, ["Name is required."]);
        var cut = Render<ErrorAlert>(p => p.Bind(a => a.Error, error, e => error = e));
        Assert.Contains("Name is required.", cut.Alert(), StringComparison.Ordinal);

        await cut.Find(".btn-close").ClickAsync();

        Assert.Null(error);
    }
}
