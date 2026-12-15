using aspire.Web.Components.Pages;

namespace aspire.Web.Tests.Pages;

public class HomeTests : WebTest
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Today);

    private IRenderedComponent<Home> RenderPage(DashboardData data)
    {
        Api.Returns("/dashboard", data);
        return Render<Home>();
    }

    [Fact]
    public void WhileLoading_ShowsASpinner()
    {
        var gate = Api.Hold("GET /dashboard");
        var cut = RenderPage(new DashboardData());
        Assert.Contains("Loading dashboard...", cut.Markup, StringComparison.Ordinal);

        gate.SetResult();

        cut.WaitForAssertion(() => Assert.Equal("Dashboard", cut.Find("h1").Text()));
    }

    [Fact]
    public void EmptyClub_LeavesOutWhatItHasNothingFor()
    {
        var cut = RenderPage(new DashboardData());

        Assert.Contains("No completed competitions yet.", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("new this year", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("upcoming", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Next up", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Top Scorers", cut.Markup, StringComparison.Ordinal);
        // No members must not mean dividing by zero.
        Assert.All(cut.FindAll(".progress-bar[title]"), bar => Assert.Equal("width:0%", bar.GetAttribute("style")));
    }

    [Fact]
    public void Numbers_AreShown()
    {
        var cut = RenderPage(new DashboardData
        {
            Members = new() { TotalActive = 40, NewThisYear = 5 },
            Fees = new() { Paid = 30, Partial = 2, Unpaid = 4, NoFee = 4, TotalCollected = 500, TotalOutstanding = 360, CollectionRatePct = 79 },
            Competitions = new() { TotalThisYear = 6, UpcomingCount = 2 }
        });

        Assert.Equal(["40", "500 kr", "79%", "6"], cut.FindAll(".fs-1").Select(e => e.Text()));
        Assert.Contains("+5 new this year", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("2 upcoming", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("360 kr", cut.Markup, StringComparison.Ordinal);
        // Slices too thin for their label go without one.
        Assert.Equal(["75%", "", "10%", "10%"], cut.FindAll(".progress-bar[title]").Select(e => e.Text()));
    }

    [Theory]
    [InlineData(0, "today")]
    [InlineData(1, "in 1 day")]
    [InlineData(12, "in 12 days")]
    public void NextCompetition_CountsDown(int days, string badge)
    {
        var cut = RenderPage(new DashboardData
        {
            Competitions = new() { NextCompetition = new() { Name = "Winter Cup", Date = Today.AddDays(days), Location = "Sundsvall" } }
        });

        Assert.Contains("Next up: Winter Cup", cut.Find(".alert-info").Text(), StringComparison.Ordinal);
        Assert.Equal(badge, cut.Find(".alert-info .badge").Text());
    }

    [Fact]
    public void RecentCompetitionsAndTopScorers_AreListed()
    {
        var cut = RenderPage(new DashboardData
        {
            RecentCompetitions = [new() { Name = "Spring Open", Location = "Range", Type = CompetitionType.Field, ParticipantCount = 12 }],
            TopScorers =
            [
                new() { MemberName = "Anna Berg", BowClass = BowClass.Barebow, Score = 560, CompetitionName = "Spring Open" },
                new() { MemberName = "Bo Ek", Score = 510, CompetitionName = "Winter Cup" }
            ]
        });

        Assert.Contains("12 participants", cut.Find(".list-group-item").Text(), StringComparison.Ordinal);
        Assert.Equal("Anna Berg Barebow 560 Spring Open", cut.Row("Anna").Text());
        Assert.NotNull(cut.Row("Anna").QuerySelector(".bi-trophy-fill"));
        Assert.StartsWith("2 Bo Ek", cut.Row("Bo").Text(), StringComparison.Ordinal);
    }
}
