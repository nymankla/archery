using aspire.Web.Components.Pages;
using Microsoft.AspNetCore.Components;

namespace aspire.Web.Tests.Pages;

/// <summary>A page that can't load its data says so and offers to try again. An unhandled failure would end the session.</summary>
public class LoadFailureTests : WebTest
{
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly string[] Dates = ["2026-03-09"];
    private static readonly string Fees = $"/membership-fees/overview?year={DateTime.Today.Year}";
    private static readonly string Attendance = $"/training-attendance/by-date?date={DateTime.Today:yyyy-MM-dd}";
    private static readonly string MemberFees = $"/membership-fees/member/{Id}";
    private static readonly string Participants = $"/competition-participants/competition/{Id}";
    private static readonly string Results = $"/competition-results/competition/{Id}";

    private static readonly Member Anna = new() { Id = Id, FirstName = "Anna", LastName = "Berg" };
    private static readonly Member Bo = new() { Id = Guid.NewGuid(), FirstName = "Bo", LastName = "Ek" };

    public LoadFailureTests()
    {
        Api.Returns("/dashboard", new DashboardData());
        Api.Returns("/members", new[] { Anna, Bo });
        Api.Returns($"/members/{Id}", Anna);
        Api.Returns(MemberFees, new[] { new MembershipFee { Id = Id, Year = 2025 } });
        Api.Returns("/competitions", new[] { new Competition { Id = Id, Name = "Winter Cup" } });
        Api.Returns($"/competitions/{Id}", new Competition { Id = Id, Name = "Winter Cup" });
        Api.Returns(Participants, new[] { new CompetitionParticipant { Id = Id, MemberId = Id, Member = Anna } });
        Api.Returns(Results, new[] { new CompetitionResult { Id = Id, MemberId = Id, Member = Anna } });
        Api.Returns("/external-participants", new[] { new ExternalParticipant { Id = Id, FirstName = "Gustav", LastName = "Holm" } });
        Api.Returns(Fees, new[] { new MemberFeeOverview { MemberId = Id, FirstName = "Anna", LastName = "Berg" } });
        Api.Returns(Attendance, null);
        Api.Returns("/training-attendance/dates", Dates);
    }

    private async Task AssertRecoversAsync<TPage>(string url, string message, string loaded, object data) where TPage : IComponent
    {
        Api.IsUnreachable(url);
        var cut = Render<TPage>(p => { if (typeof(TPage).GetProperty("Id") is not null) { p.TryAdd("Id", Id); } });

        Assert.Contains($"{message} The server did not answer.", cut.Alert(), StringComparison.Ordinal);
        Assert.DoesNotContain("Loading", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain(loaded, cut.Markup, StringComparison.Ordinal);

        // Still down: the message stays and the button can be used again.
        await cut.Button("Try again").ClickAsync();
        Assert.False(cut.Button("Try again").HasAttribute("disabled"));

        Api.Returns(url, data);
        await cut.Button("Try again").ClickAsync();

        Assert.Empty(cut.FindAll(".alert-danger"));
        Assert.Contains(loaded, cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public Task Home_Recovers() =>
        AssertRecoversAsync<Home>("/dashboard", "Could not load the dashboard.", "Fee Summary", new DashboardData());

    [Fact]
    public Task Members_Recovers() =>
        AssertRecoversAsync<Members>("/members", "Could not load the members.", "Anna Berg", new[] { Anna });

    [Fact]
    public Task Competitions_Recovers() => AssertRecoversAsync<Competitions>(
        "/competitions", "Could not load the competitions.", "Winter Cup", new[] { new Competition { Name = "Winter Cup" } });

    [Fact]
    public Task ExternalParticipants_Recovers() => AssertRecoversAsync<ExternalParticipants>(
        "/external-participants", "Could not load the external participants.", "Gustav Holm",
        new[] { new ExternalParticipant { FirstName = "Gustav", LastName = "Holm" } });

    [Fact]
    public Task FeeOverview_Recovers() => AssertRecoversAsync<FeeOverview>(
        Fees, "Could not load the fees.", "Anna Berg", new[] { new MemberFeeOverview { FirstName = "Anna", LastName = "Berg" } });

    [Fact]
    public Task MemberDetail_Recovers() =>
        AssertRecoversAsync<MemberDetail>($"/members/{Id}", "Could not load the member.", "Anna Berg", Anna);

    [Fact]
    public Task MemberDetail_RecoversItsFees() =>
        AssertRecoversAsync<MemberDetail>(MemberFees, "Could not load the fees.", "No fees recorded.", Array.Empty<MembershipFee>());

    [Fact]
    public Task CompetitionDetail_Recovers() => AssertRecoversAsync<CompetitionDetail>(
        $"/competitions/{Id}", "Could not load the competition.", "Winter Cup", new Competition { Name = "Winter Cup" });

    // The forms are built from these, so the page waits for all of them.
    [Theory]
    [InlineData("/members")]
    [InlineData("/external-participants")]
    [InlineData("participants")]
    [InlineData("results")]
    public Task CompetitionDetail_NeedsEverythingItLoads(string part) => AssertRecoversAsync<CompetitionDetail>(
        part switch { "participants" => Participants, "results" => Results, _ => part },
        "Could not load the competition.", "Winter Cup", Array.Empty<object>());

    [Theory]
    [InlineData("/members")]
    [InlineData("/external-participants")]
    public Task TrainingAttendance_Recovers(string url) => AssertRecoversAsync<TrainingAttendance>(
        url, "Could not load the attendance.", "Save Attendance", Array.Empty<object>());

    [Fact]
    public Task TrainingHistory_Recovers() => AssertRecoversAsync<TrainingHistory>(
        "/training-attendance/dates", "Could not load the training history.", "2026-03-09", Dates);

    [Fact]
    public async Task TrainingHistory_RecoversTheChosenSession()
    {
        const string session = "/training-attendance/by-date?date=2026-03-09";
        Api.IsUnreachable(session);
        var cut = Render<TrainingHistory>();

        await cut.Find("select").SetAsync("2026-03-09");
        Assert.Contains("Could not load the training history.", cut.Alert(), StringComparison.Ordinal);
        Assert.DoesNotContain("Loading", cut.Markup, StringComparison.Ordinal);

        Api.Returns(session, new TrainingSessionDetail());
        await cut.Button("Try again").ClickAsync();

        Assert.Empty(cut.FindAll(".alert-danger"));
        Assert.Contains("No attendees recorded for this date.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void DeletedMember_IsExplainedWithAWayBack()
    {
        Api.IsMissing($"/members/{Id}");

        var cut = Render<MemberDetail>(p => p.Add(d => d.Id, Id));

        Assert.Equal("This member doesn't exist. They may have been deleted.", cut.Alert());
        Assert.Empty(cut.FindAll("button"));
        Assert.Equal("/members", cut.Find("a").GetAttribute("href"));
    }

    [Fact]
    public void DeletedCompetition_IsExplainedWithAWayBack()
    {
        Api.IsMissing($"/competitions/{Id}");

        var cut = Render<CompetitionDetail>(p => p.Add(d => d.Id, Id));

        Assert.Equal("This competition doesn't exist. It may have been deleted.", cut.Alert());
        Assert.Empty(cut.FindAll("button"));
        Assert.Equal("/competitions", cut.Find("a").GetAttribute("href"));
    }

    [Fact]
    public async Task FailedReloadAfterAChange_KeepsTheListOnScreen()
    {
        var cut = Render<Members>();
        await cut.Row("Bo").Button("Delete").ClickAsync();

        Api.IsUnreachable("/members");
        await cut.Dialog().Button("Delete").ClickAsync();

        Assert.Contains("Could not load the members.", cut.Alert(), StringComparison.Ordinal);
        Assert.Equal(["Anna Berg", "Bo Ek"], cut.Column(0));

        Api.Returns("/members", new[] { Anna });
        await cut.Button("Try again").ClickAsync();
        Assert.Equal(["Anna Berg"], cut.Column(0));
    }

    [Fact]
    public async Task FailedReloadOfResults_KeepsTheCompetitionOnScreen()
    {
        var cut = Render<CompetitionDetail>(p => p.Add(d => d.Id, Id));
        Api.IsUnreachable(Results);
        await cut.FindAll("tbody")[1].Button("Delete").ClickAsync();
        await cut.Dialog().Button("Delete").ClickAsync();

        Assert.Contains("Could not load the latest changes.", cut.Alert(), StringComparison.Ordinal);
        Assert.Equal("Winter Cup", cut.Find("h1").Text());
    }

    // Each list keeps its own state, so the results reloading fine doesn't hide that the participants are out of date.
    [Fact]
    public async Task FailedReloadOfParticipants_StaysReportedAfterTheResultsReload()
    {
        var cut = Render<CompetitionDetail>(p => p.Add(d => d.Id, Id));
        Api.IsUnreachable(Participants);
        await cut.FindAll("tbody")[0].Button("Remove").ClickAsync();
        await cut.Dialog().Button("Remove").ClickAsync();

        await cut.FindAll("tbody")[1].Button("Delete").ClickAsync();
        await cut.Dialog().Button("Delete").ClickAsync();

        Assert.Contains("Could not load the latest changes.", cut.Alert(), StringComparison.Ordinal);
        Assert.Contains("Anna Berg", cut.FindAll("tbody")[0].TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FeesOfAnotherYear_AreNotLeftOnScreen()
    {
        var lastYear = DateTime.Today.Year - 1;
        Api.IsUnreachable($"/membership-fees/overview?year={lastYear}");
        var cut = Render<FeeOverview>();

        await cut.Filter($"{lastYear}").SetAsync($"{lastYear}");

        Assert.Contains("Could not load the fees.", cut.Alert(), StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("tbody"));
    }

    [Fact]
    public async Task WhileTryingAgain_TheButtonIsOff()
    {
        Api.IsUnreachable("/members");
        var cut = Render<Members>();
        var gate = Api.Hold("GET /members");

        var retry = cut.Button("Try again").ClickAsync();
        Assert.True(cut.Button("Try again").HasAttribute("disabled"));

        gate.SetResult();
        await retry;
        Assert.False(cut.Button("Try again").HasAttribute("disabled"));
    }
}
