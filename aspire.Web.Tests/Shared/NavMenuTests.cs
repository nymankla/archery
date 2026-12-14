using System.Security.Claims;
using aspire.Web.Components.Layout;
using Bunit.TestDoubles;

namespace aspire.Web.Tests.Shared;

public class NavMenuTests : WebTest
{
    [Fact]
    public void SignedOut_HasNoLogoutLink()
    {
        AddAuthorization();

        Assert.Empty(Render<NavMenu>().FindAll(".logout-link"));
    }

    [Theory]
    [InlineData("name", "Anna Berg", "Anna Berg")]
    [InlineData("preferred_username", "anna", "anna")]
    [InlineData("other", "x", "login-name")]
    public void SignedIn_ShowsTheBestNameAvailable(string claim, string value, string shown)
    {
        AddAuthorization().SetAuthorized("login-name").SetClaims(new Claim(claim, value));

        var cut = Render<NavMenu>();

        Assert.Equal(shown, cut.Find(".username").Text());
        Assert.Equal("/logout", cut.Find(".logout-link").GetAttribute("href"));
    }

    [Fact]
    public void Layout_ShowsTheMenuAroundThePage()
    {
        AddAuthorization();

        var cut = Render<MainLayout>(p => p.Add(l => l.Body, "<p id=\"page\">Page</p>"));

        Assert.Equal(7, cut.FindAll("header .nav-link").Count);
        Assert.Equal("Page", cut.Find("main #page").Text());
    }
}
