using System.Security.Claims;
using aspire.Web.Components.Layout;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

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
        Assert.Equal("Log out", cut.Find(".logout-link").Text());
    }

    [Fact]
    public void Layout_ShowsTheMenuAroundThePage()
    {
        AddAuthorization();

        var cut = Render<MainLayout>(p => p.Add(l => l.Body, "<p id=\"page\">Page</p>"));

        Assert.Equal(7, cut.FindAll("header .nav-link").Count);
        Assert.Equal("Page", cut.Find("main #page").Text());
    }

    [Fact]
    public void Menu_LinksEveryPageWithAnIcon()
    {
        AddAuthorization();

        var links = Render<NavMenu>().FindAll(".nav-links a");

        Assert.Equal(
            [("", "Dashboard"), ("members", "Members"), ("competitions", "Competitions"), ("fees", "Fees"),
             ("training-attendance", "Training"), ("training-history", "Training History"),
             ("external-participants", "External Participants")],
            links.Select(a => (a.GetAttribute("href"), a.Text())));
        Assert.All(links, a => Assert.Equal("true", a.QuerySelector("svg.menu-icon")?.GetAttribute("aria-hidden")));
    }

    [Theory]
    [InlineData("", "Dashboard")]
    [InlineData("members", "Members")]
    [InlineData("members/6a1d4c3e-0000-0000-0000-000000000001", "Members")]
    [InlineData("training-history", "Training History")]
    public void CurrentPage_IsTheOnlyOneMarked(string url, string marked)
    {
        AddAuthorization();
        Services.GetRequiredService<NavigationManager>().NavigateTo(url);

        var active = Render<NavMenu>().FindAll(".nav-links a.active");

        Assert.Equal([marked], active.Select(a => a.Text()));
    }

    // The links fold behind this button on narrow screens; each page load must render it closed.
    [Fact]
    public void MenuButton_StartsClosed()
    {
        AddAuthorization();

        var toggle = Render<NavMenu>().Find("details.menu-toggle");

        Assert.False(toggle.HasAttribute("open"));
        Assert.Equal("Menu", toggle.QuerySelector("summary")?.Text());
    }

    [Fact]
    public void Brand_HasTheTargetRoundelHiddenFromScreenReaders()
    {
        AddAuthorization();

        var brand = Render<NavMenu>().Find("a.brand");

        Assert.Equal("Archery Club", brand.Text());
        Assert.Equal("true", brand.QuerySelector("svg")?.GetAttribute("aria-hidden"));
        Assert.Equal(["#FFFFFF", "#17211B", "#2F6FB0", "#C8322A", "#F2C230"],
            brand.QuerySelectorAll("circle").Select(c => c.GetAttribute("fill")));
    }

    public static TheoryData<MenuIconKind> Kinds => [.. Enum.GetValues<MenuIconKind>()];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EveryIconKind_DrawsSomething(MenuIconKind kind)
    {
        var icon = Render<MenuIcon>(p => p.Add(i => i.Kind, kind)).Find("svg");

        Assert.NotEmpty(icon.Children);
    }

    [Fact]
    public void UnknownIconKind_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Render<MenuIcon>(p => p.Add(i => i.Kind, (MenuIconKind)99)));
}
