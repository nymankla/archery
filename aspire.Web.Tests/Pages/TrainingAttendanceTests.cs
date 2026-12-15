using AngleSharp.Dom;
using aspire.Web.Components.Pages;

namespace aspire.Web.Tests.Pages;

public class TrainingAttendanceTests : WebTest
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Today);

    private static readonly Member Anna = new() { Id = Guid.NewGuid(), FirstName = "Anna", LastName = "Berg" };
    private static readonly Member Bo = new() { Id = Guid.NewGuid(), FirstName = "Bo", LastName = "Ek", IsActive = false };
    private static readonly ExternalParticipant Gustav = new() { Id = Guid.NewGuid(), FirstName = "Gustav", LastName = "Holm", ClubAffiliation = "Umeå BK" };
    private static readonly ExternalParticipant Olle = new() { Id = Guid.NewGuid(), FirstName = "Olle", LastName = "Lund" };

    private static string ByDate(DateOnly date) => $"/training-attendance/by-date?date={date:yyyy-MM-dd}";

    private static TrainingSessionDetail Session(string? notes, params TrainingAttendeeInfo[] attendees) =>
        new() { SessionId = Guid.NewGuid(), Notes = notes, Attendees = [.. attendees] };

    private IRenderedComponent<TrainingAttendance> RenderPage(TrainingSessionDetail? today = null)
    {
        Api.Returns("/members", new[] { Bo, Anna });
        Api.Returns("/external-participants", new[] { Olle, Gustav });
        Api.Returns(ByDate(Today), today);
        return Render<TrainingAttendance>();
    }

    private static IElement Box(IRenderedComponent<TrainingAttendance> cut, Guid id) => cut.Find($"input[type=checkbox][id$='{id}']");

    private static string[] Names(IRenderedComponent<TrainingAttendance> cut, string kind) =>
        [.. cut.FindAll($"input[id^='{kind}-'] + label").Select(l => l.Text())];

    private static string Total(IRenderedComponent<TrainingAttendance> cut) =>
        Assert.Single(cut.FindAll("strong"), s => s.Text() == "Total selected:").ParentElement!.Text();

    [Fact]
    public void WhileLoading_SaysSo()
    {
        var gate = Api.Hold("GET /external-participants");
        var cut = RenderPage();
        Assert.Contains("Loading...", cut.Markup, StringComparison.Ordinal);

        gate.SetResult();

        cut.WaitForAssertion(() => Assert.Equal("Total selected: 0", Total(cut)));
    }

    [Fact]
    public void SavedAttendance_IsTickedFromTheStart()
    {
        var cut = RenderPage(Session("Indoor", new() { MemberId = Anna.Id }, new() { ExternalParticipantId = Gustav.Id }));

        Assert.True(Box(cut, Anna.Id).HasAttribute("checked"));
        Assert.True(Box(cut, Gustav.Id).HasAttribute("checked"));
        Assert.False(Box(cut, Olle.Id).HasAttribute("checked"));
        Assert.Equal("Indoor", cut.Field("Notes (optional)").GetAttribute("value"));
        Assert.Equal("Total selected: 2", Total(cut));
    }

    [Fact]
    public async Task InactiveMembers_AreHiddenUntilAskedFor()
    {
        var cut = RenderPage();
        Assert.Equal(["Anna Berg"], Names(cut, "member"));

        await cut.Find("#activeOnly").SetAsync(false);

        Assert.Equal(["Anna Berg", "Bo Ek Inactive"], Names(cut, "member"));
    }

    [Fact]
    public async Task Search_NarrowsEachListOnItsOwn()
    {
        var cut = RenderPage();
        Assert.Equal(["Gustav Holm (Umeå BK)", "Olle Lund"], Names(cut, "external"));

        await cut.Find("input[placeholder='Search members...']").TypeAsync("nobody");
        Assert.Empty(Names(cut, "member"));
        Assert.Equal(2, Names(cut, "external").Length);

        await cut.Find("input[placeholder='Search external participants...']").TypeAsync("UMEÅ");
        Assert.Equal(["Gustav Holm (Umeå BK)"], Names(cut, "external"));
    }

    [Fact]
    public async Task Save_SendsWhoIsTicked()
    {
        var cut = RenderPage(Session(null, new TrainingAttendeeInfo { ExternalParticipantId = Olle.Id }));
        await Box(cut, Anna.Id).SetAsync(true);
        await Box(cut, Gustav.Id).SetAsync(true);
        await Box(cut, Olle.Id).SetAsync(false);
        await cut.Field("Notes (optional)").SetAsync("Windy");

        await cut.Button("Save Attendance").ClickAsync();

        var sent = Api.Sent<SaveTrainingAttendanceRequest>($"PUT {ByDate(Today)}");
        Assert.Equal("Windy", sent.Notes);
        Assert.Equal([Anna.Id], sent.MemberIds);
        Assert.Equal([Gustav.Id], sent.ExternalParticipantIds);
        Assert.Equal($"Saved attendance for {Today:yyyy-MM-dd} with 2 participant(s).", cut.Find(".alert-success").Text());
    }

    [Fact]
    public async Task WhileSaving_TheButtonIsOff()
    {
        var cut = RenderPage();
        var gate = Api.Hold($"PUT {ByDate(Today)}");

        var saving = cut.Button("Save Attendance").ClickAsync();
        Assert.True(cut.Button("Save Attendance").HasAttribute("disabled"));

        gate.SetResult();
        await saving;
        Assert.False(cut.Button("Save Attendance").HasAttribute("disabled"));
    }

    [Fact]
    public async Task RejectedSave_ShowsWhyAndKeepsTheSelection()
    {
        Api.Fails($"PUT {ByDate(Today)}", "The date is in the future.");
        var cut = RenderPage();
        await Box(cut, Anna.Id).SetAsync(true);

        await cut.Button("Save Attendance").ClickAsync();

        Assert.Contains("The date is in the future.", cut.Alert(), StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".alert-success"));
        Assert.Equal("Total selected: 1", Total(cut));
    }

    [Fact]
    public async Task ClearSelection_UnticksEveryone()
    {
        var cut = RenderPage(Session(null, new() { MemberId = Anna.Id }, new() { ExternalParticipantId = Gustav.Id }));

        await Box(cut, Anna.Id).SetAsync(false);
        Assert.Equal("Total selected: 1", Total(cut));
        await cut.Button("Clear Selection").ClickAsync();

        Assert.Equal("Total selected: 0", Total(cut));
    }

    [Fact]
    public async Task AnotherDate_LoadsThatDaysAttendance()
    {
        var other = Today.AddDays(-7);
        Api.Returns(ByDate(other), Session("Outdoor", new TrainingAttendeeInfo { ExternalParticipantId = Olle.Id }));
        var cut = RenderPage(Session("Indoor", new TrainingAttendeeInfo { MemberId = Anna.Id }));
        await cut.Button("Save Attendance").ClickAsync();

        await cut.Field("Training Date").TypeAsync($"{other:yyyy-MM-dd}");

        Assert.False(Box(cut, Anna.Id).HasAttribute("checked"));
        Assert.True(Box(cut, Olle.Id).HasAttribute("checked"));
        Assert.Equal("Outdoor", cut.Field("Notes (optional)").GetAttribute("value"));
        // The message was about the other date.
        Assert.Empty(cut.FindAll(".alert-success"));
    }

    // Saving replaces the whole day, so another day's ticks must never be saved on it.
    [Fact]
    public async Task DateThatCannotLoad_HidesTheListsUntilItDoes()
    {
        var other = Today.AddDays(-7);
        Api.IsUnreachable(ByDate(other));
        var cut = RenderPage(Session("Indoor", new TrainingAttendeeInfo { MemberId = Anna.Id }));

        await cut.Field("Training Date").TypeAsync($"{other:yyyy-MM-dd}");

        Assert.Contains("Could not load the attendance. The server did not answer.", cut.Alert(), StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("input[type=checkbox]"));
        Assert.DoesNotContain(cut.FindAll("button"), b => b.Text() == "Save Attendance");

        Api.Returns(ByDate(other), Session(null, new TrainingAttendeeInfo { ExternalParticipantId = Olle.Id }));
        await cut.Button("Try again").ClickAsync();

        Assert.False(Box(cut, Anna.Id).HasAttribute("checked"));
        Assert.True(Box(cut, Olle.Id).HasAttribute("checked"));
    }

    [Fact]
    public async Task WhileADateLoads_SavingIsOff()
    {
        var other = Today.AddDays(-7);
        var gate = Api.Hold($"GET {ByDate(other)}");
        Api.Returns(ByDate(other), null);
        var cut = RenderPage(Session("Indoor", new TrainingAttendeeInfo { MemberId = Anna.Id }));

        var loading = cut.Field("Training Date").TypeAsync($"{other:yyyy-MM-dd}");
        Assert.True(cut.Button("Save Attendance").HasAttribute("disabled"));

        gate.SetResult();
        await loading;
        Assert.False(cut.Button("Save Attendance").HasAttribute("disabled"));
    }

    [Fact]
    public async Task LateAnswerForAnEarlierChoice_IsIgnored()
    {
        var slow = Today.AddDays(-7);
        var quick = Today.AddDays(-14);
        var gate = Api.Hold($"GET {ByDate(slow)}");
        Api.Returns(ByDate(slow), Session("Slow", new TrainingAttendeeInfo { MemberId = Anna.Id }));
        Api.Returns(ByDate(quick), Session("Quick", new TrainingAttendeeInfo { ExternalParticipantId = Olle.Id }));
        var cut = RenderPage();

        var first = cut.Field("Training Date").TypeAsync($"{slow:yyyy-MM-dd}");
        await cut.Field("Training Date").TypeAsync($"{quick:yyyy-MM-dd}");
        gate.SetResult();
        await first;

        Assert.Equal("Quick", cut.Field("Notes (optional)").GetAttribute("value"));
        Assert.False(Box(cut, Anna.Id).HasAttribute("checked"));
        Assert.False(cut.Button("Save Attendance").HasAttribute("disabled"));
    }

    [Fact]
    public async Task DateWithoutASession_StartsEmpty()
    {
        var other = Today.AddDays(-7);
        Api.Returns(ByDate(other), null);
        var cut = RenderPage(Session("Indoor", new TrainingAttendeeInfo { MemberId = Anna.Id }));

        await cut.Field("Training Date").TypeAsync($"{other:yyyy-MM-dd}");

        Assert.Equal("Total selected: 0", Total(cut));
        Assert.True(string.IsNullOrEmpty(cut.Field("Notes (optional)").GetAttribute("value")));
    }
}
