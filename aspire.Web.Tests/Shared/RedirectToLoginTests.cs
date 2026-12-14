using aspire.Web.Components.Shared;
using Bunit.TestDoubles;
using Microsoft.Extensions.DependencyInjection;

namespace aspire.Web.Tests.Shared;

public class RedirectToLoginTests : WebTest
{
    [Fact]
    public void GoesToLoginAndRemembersThePage()
    {
        var navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo("members?x=1");

        Render<RedirectToLogin>();

        Assert.Equal("http://localhost/login?returnUrl=http%3A%2F%2Flocalhost%2Fmembers%3Fx%3D1", navigation.Uri);
        Assert.True(navigation.History.First().Options.ForceLoad);
    }
}
