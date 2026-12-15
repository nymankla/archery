using aspire.Web.Components.Pages;

namespace aspire.Web.Tests.Pages;

public class TrainingHistoryTests : WebTest
{
    private const string ByDate = "/training-attendance/by-date?date=2026-03-09";
    private const string Export = "/training-attendance/by-date/export?date=2026-03-09&format=";

    private static readonly TrainingSessionDetail Session = new()
    {
        SessionId = Guid.NewGuid(),
        Date = new DateOnly(2026, 3, 9),
        Notes = "Indoor",
        Attendees =
        [
            new() { MemberId = Guid.NewGuid(), MemberFirstName = "Bo", MemberLastName = "Ek" },
            new() { MemberId = Guid.NewGuid(), MemberFirstName = "Anna", MemberLastName = "Berg", MemberPersonnummer = "199005170000" },
            new() { ExternalParticipantId = Guid.NewGuid(), ExternalParticipantFirstName = "Gustav", ExternalParticipantLastName = "Holm" }
        ]
    };

    private static readonly string[] Dates = ["2026-03-09", "2026-03-02"];

    private async Task<IRenderedComponent<TrainingHistory>> OpenAsync(TrainingSessionDetail session)
    {
        Api.Returns("/training-attendance/dates", Dates);
        Api.Returns(ByDate, session);
        var cut = Render<TrainingHistory>();
        await cut.Find("select").SetAsync("2026-03-09");
        return cut;
    }

    [Fact]
    public void NoSessions_SaysSo()
    {
        var gate = Api.Hold("GET /training-attendance/dates");
        Api.Returns("/training-attendance/dates", Array.Empty<string>());
        var cut = Render<TrainingHistory>();
        Assert.Contains("Loading available dates...", cut.Markup, StringComparison.Ordinal);

        gate.SetResult();

        cut.WaitForAssertion(() => Assert.Contains("No training sessions recorded yet.", cut.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task PickingADate_ListsMembersAndGuestsByLastName()
    {
        var cut = await OpenAsync(Session);

        Assert.Equal(["-- Select a date --", "2026-03-09", "2026-03-02"], cut.FindAll("option").Select(o => o.Text()));
        Assert.Equal(["Club Members (2)", "External Participants (1)"], cut.FindAll("h5").Select(h => h.Text()));
        Assert.Equal(["Anna Berg 199005170000", "Bo Ek —", "Gustav Holm"], cut.FindAll("tbody tr").Select(r => r.Text()));
        Assert.Equal("Notes: Indoor", cut.Find(".alert-info").Text());
    }

    [Fact]
    public async Task WhileTheSessionLoads_SaysSo()
    {
        var gate = Api.Hold($"GET {ByDate}");
        Api.Returns("/training-attendance/dates", Dates);
        Api.Returns(ByDate, Session);
        var cut = Render<TrainingHistory>();

        var picking = cut.Find("select").SetAsync("2026-03-09");
        Assert.Contains("Loading attendance data...", cut.Markup, StringComparison.Ordinal);

        gate.SetResult();
        await picking;
        Assert.DoesNotContain("Loading", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EmptySession_HasNothingToExport()
    {
        var cut = await OpenAsync(new TrainingSessionDetail());

        Assert.Contains("No attendees recorded for this date.", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("button"));
        Assert.Empty(cut.FindAll(".alert-info"));
    }

    [Fact]
    public async Task ClearingTheDate_HidesTheSession()
    {
        var cut = await OpenAsync(Session);

        await cut.Find("select").SetAsync("");

        Assert.Empty(cut.FindAll(".card-header"));
        Assert.Equal(1, Api.Count($"GET {ByDate}"));
    }

    [Theory]
    [InlineData("Export CSV", "csv")]
    [InlineData("Export Excel", "xlsx")]
    public async Task Export_SavesTheFileInTheBrowser(string button, string format)
    {
        AllowDownloads();
        Api.ReturnsFile(Export + format, $"training.{format}", [1, 2, 3]);
        var cut = await OpenAsync(Session);

        await cut.Button(button).ClickAsync();

        Assert.Equal([($"training.{format}", Convert.ToBase64String([1, 2, 3]))], SavedFiles);
    }

    [Fact]
    public async Task FailedExport_ShowsWhy()
    {
        Api.Fails($"GET {Export}csv", "Export is turned off.");
        var cut = await OpenAsync(Session);

        await cut.Button("Export CSV").ClickAsync();

        Assert.Contains("Export is turned off.", cut.Alert(), StringComparison.Ordinal);
        Assert.Empty(SavedFiles);
    }
}
