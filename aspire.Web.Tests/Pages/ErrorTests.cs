using Microsoft.AspNetCore.Http;
using ErrorPage = aspire.Web.Components.Pages.Error;

namespace aspire.Web.Tests.Pages;

public class ErrorTests : WebTest
{
    [Fact]
    public void ShowsTheRequestIdToReport()
    {
        // A running trace would win over the request's own id.
        System.Diagnostics.Activity.Current = null;

        var cut = Render<ErrorPage>(p => p.AddCascadingValue<HttpContext>(new DefaultHttpContext { TraceIdentifier = "req-1" }));

        Assert.Equal("req-1", cut.Find("code").Text());
    }

    [Fact]
    public void WithoutARequest_LeavesTheIdOut()
    {
        System.Diagnostics.Activity.Current = null;

        Assert.Empty(Render<ErrorPage>().FindAll("code"));
    }
}
