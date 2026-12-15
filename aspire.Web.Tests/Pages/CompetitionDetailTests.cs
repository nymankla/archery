using aspire.Web.Components.Pages;

namespace aspire.Web.Tests.Pages;

public class CompetitionDetailTests : WebTest
{
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly string ParticipantsUrl = $"/competition-participants/competition/{Id}";
    private static readonly string ResultsUrl = $"/competition-results/competition/{Id}";

    private static readonly Member Anna = new() { Id = Guid.NewGuid(), FirstName = "Anna", LastName = "Berg" };
    private static readonly Member Bo = new() { Id = Guid.NewGuid(), FirstName = "Bo", LastName = "Ek" };
    private static readonly ExternalParticipant Gustav = new() { Id = Guid.NewGuid(), FirstName = "Gustav", LastName = "Holm", ClubAffiliation = "Umeå BK" };
    private static readonly ExternalParticipant Olle = new() { Id = Guid.NewGuid(), FirstName = "Olle", LastName = "Lund" };

    private readonly CompetitionParticipant _anna = new()
    {
        Id = Guid.NewGuid(),
        CompetitionId = Id,
        MemberId = Anna.Id,
        Member = Anna,
        BowClass = BowClass.Barebow,
        AgeClass = AgeClass.Senior,
        Gender = Gender.Female
    };

    private readonly CompetitionParticipant _gustav = new()
    {
        Id = Guid.NewGuid(),
        CompetitionId = Id,
        ExternalParticipantId = Gustav.Id,
        ExternalParticipant = Gustav,
        BowClass = BowClass.Compound,
        AgeClass = AgeClass.Master,
        Gender = Gender.Male
    };

    private readonly CompetitionResult _annaResult = new()
    {
        Id = Guid.NewGuid(),
        CompetitionId = Id,
        MemberId = Anna.Id,
        Member = Anna,
        BowClass = BowClass.Barebow,
        AgeClass = AgeClass.Senior,
        Gender = Gender.Female,
        TotalScore = 560,
        XCount = 12,
        Placement = 1,
        Notes = "Shoot-off"
    };

    private readonly CompetitionResult _gustavResult = new()
    {
        Id = Guid.NewGuid(),
        CompetitionId = Id,
        ExternalParticipantId = Gustav.Id,
        ExternalParticipant = Gustav,
        BowClass = BowClass.Compound,
        AgeClass = AgeClass.Master,
        Gender = Gender.Male,
        TotalScore = 400,
        XCount = 3,
        IsDisqualified = true
    };

    private IRenderedComponent<CompetitionDetail> RenderPage(
        CompetitionParticipant[]? participants = null, CompetitionResult[]? results = null, string? description = null)
    {
        Api.Returns($"/competitions/{Id}", new Competition
        {
            Id = Id,
            Name = "Winter Cup",
            Date = new DateOnly(2026, 2, 1),
            Location = "Sundsvall",
            RoundType = "WA 18m",
            Type = CompetitionType.Field,
            Description = description
        });
        Api.Returns("/members", new[] { Anna, Bo });
        Api.Returns("/external-participants", new[] { Gustav, Olle });
        Api.Returns(ParticipantsUrl, participants ?? []);
        Api.Returns(ResultsUrl, results ?? []);
        return Render<CompetitionDetail>(p => p.Add(d => d.Id, Id));
    }

    [Fact]
    public void ShowsTheCompetition()
    {
        var cut = RenderPage(description: "Indoor hall");

        Assert.Equal("Winter Cup", cut.Find("h1").Text());
        Assert.Equal(["2026-02-01", "Sundsvall", "WA 18m", "Field", "Indoor hall"], cut.FindAll("dd").Select(d => d.Text()));
        Assert.Contains("No participants registered yet.", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("No results recorded yet.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutADescription_LeavesItOut() => Assert.Equal(4, RenderPage().FindAll("dd").Count);

    [Fact]
    public void WhileLoading_SaysSo()
    {
        var gate = Api.Hold($"GET /competitions/{Id}");
        var cut = RenderPage();
        Assert.Contains("Loading...", cut.Markup, StringComparison.Ordinal);

        gate.SetResult();

        cut.WaitForAssertion(() => Assert.Equal("Winter Cup", cut.Find("h1").Text()));
    }

    // ---------- participants ----------

    [Fact]
    public void Participants_OfferToEnterAResultOnlyWhenOneIsMissing()
    {
        var cut = RenderPage([_gustav, _anna], [_annaResult]);

        Assert.Equal("Anna Berg Barebow Senior Female Remove", cut.FindAll("tbody")[0].Children[0].Text());
        Assert.Equal("Gustav Holm Compound Master Male Enter Result Remove", cut.Row("Compound").Text());
    }

    [Theory]
    [InlineData("Participant", "Gustav Holm")] // The list starts sorted by name, so this flips it.
    [InlineData("Bow Class", "Gustav Holm")]
    [InlineData("Age Class", "Anna Berg")]
    [InlineData("Gender", "Gustav Holm")]
    public async Task Participants_CanBeSorted(string header, string first)
    {
        var cut = RenderPage([_anna, _gustav]);

        await cut.SortByAsync(header);

        Assert.Equal(first, cut.Column(0)[0]);
    }

    [Theory]
    [InlineData("All types", "Member", "Anna Berg")]
    [InlineData("All types", "External", "Gustav Holm")]
    [InlineData("All bow classes", "Compound", "Gustav Holm")]
    public async Task Participants_CanBeFiltered(string filter, string value, string match)
    {
        var cut = RenderPage([_anna, _gustav]);

        await cut.Filter(filter).SetAsync(value);

        Assert.Equal([match], cut.Column(0));
    }

    [Fact]
    public async Task ClearingParticipantFilters_BringsEveryoneBack()
    {
        var cut = RenderPage([_anna]);
        await cut.Filter("All types").SetAsync("External");
        Assert.Contains("No participants match the current filter.", cut.Markup, StringComparison.Ordinal);

        await cut.Button("✕ Clear").ClickAsync();

        Assert.Equal(["Anna Berg"], cut.Column(0));
    }

    [Fact]
    public async Task RegisterMember_SendsTheFormAndReloads()
    {
        var cut = RenderPage();
        await cut.Button("Register Participant").ClickAsync();

        await cut.Field("Member").SetAsync(Anna.Id.ToString());
        await cut.Field("Bow Class").SetAsync("Barebow");
        await cut.Field("Age Class").SetAsync("Senior");
        await cut.Field("Gender").SetAsync("Female");
        Api.Returns(ParticipantsUrl, new[] { _anna });
        await cut.Find("form").SubmitAsync();

        var sent = Api.Sent<CompetitionParticipant>("POST /competition-participants");
        Assert.Equal((Id, Anna.Id, null), (sent.CompetitionId, sent.MemberId, sent.ExternalParticipantId));
        Assert.Equal((BowClass.Barebow, AgeClass.Senior, Gender.Female), (sent.BowClass, sent.AgeClass, sent.Gender));
        Assert.Empty(cut.FindAll("form"));
        Assert.Equal(["Anna Berg"], cut.Column(0));
    }

    [Fact]
    public async Task RegisterGuest_DropsAMemberPickedBeforeSwitching()
    {
        var cut = RenderPage();
        await cut.Button("Register Participant").ClickAsync();
        await cut.Field("Member").SetAsync(Anna.Id.ToString());

        await cut.Find("#ppExternal").SetAsync("on");
        Assert.Equal(["-- Select --", "Gustav Holm (Umeå BK)", "Olle Lund (no club)"],
            cut.Field("External Participant").Children.Select(o => o.Text()));
        await cut.Field("External Participant").SetAsync(Gustav.Id.ToString());
        await cut.Find("form").SubmitAsync();

        var sent = Api.Sent<CompetitionParticipant>("POST /competition-participants");
        Assert.Equal((null, Gustav.Id), (sent.MemberId, sent.ExternalParticipantId));
    }

    [Fact]
    public async Task RegisterMember_DropsAGuestPickedBeforeSwitching()
    {
        var cut = RenderPage();
        await cut.Button("Register Participant").ClickAsync();
        await cut.Find("#ppExternal").SetAsync("on");
        await cut.Field("External Participant").SetAsync(Gustav.Id.ToString());

        await cut.Find("#ppMember").SetAsync("on");
        await cut.Field("Member").SetAsync(Anna.Id.ToString());
        await cut.Find("form").SubmitAsync();

        var sent = Api.Sent<CompetitionParticipant>("POST /competition-participants");
        Assert.Equal((Anna.Id, null), (sent.MemberId, sent.ExternalParticipantId));
    }

    [Fact]
    public async Task RegisterNobody_IsStoppedBeforeTheServer()
    {
        var cut = RenderPage();
        await cut.Button("Register Participant").ClickAsync();
        // Back and forth ends up on members again.
        await cut.Find("#ppExternal").SetAsync("on");
        await cut.Find("#ppMember").SetAsync("on");

        await cut.Find("form").SubmitAsync();

        Assert.Equal("Please select a participant.", cut.Alert());
        Assert.Equal(0, Api.Count("POST /competition-participants"));

        await cut.Button("Cancel").ClickAsync();
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public async Task RejectedRegistration_ShowsWhyAndKeepsTheForm()
    {
        Api.Fails("POST /competition-participants", "Already registered.");
        var cut = RenderPage();
        await cut.Button("Register Participant").ClickAsync();
        await cut.Field("Member").SetAsync(Anna.Id.ToString());

        await cut.Find("form").SubmitAsync();

        Assert.Contains("Already registered.", cut.Alert(), StringComparison.Ordinal);
        Assert.Single(cut.FindAll("form"));
    }

    [Fact]
    public async Task RemoveParticipant_AsksFirstAndReloads()
    {
        var cut = RenderPage([_anna]);
        await cut.Row("Anna").Button("Remove").ClickAsync();
        Assert.Contains("Remove Anna Berg from this competition?", cut.Dialog().Text(), StringComparison.Ordinal);

        Api.Returns(ParticipantsUrl, Array.Empty<CompetitionParticipant>());
        await cut.Dialog().Button("Remove").ClickAsync();

        Assert.Equal(1, Api.Count($"DELETE /competition-participants/{_anna.Id}"));
        Assert.Contains("No participants registered yet.", cut.Markup, StringComparison.Ordinal);
    }

    // ---------- results ----------

    [Fact]
    public void Results_AreHighestScoreFirstWithDisqualificationsMarked()
    {
        var cut = RenderPage(results: [_gustavResult, _annaResult]);

        Assert.Equal("1 Anna Berg Barebow Senior Female 560 12 Edit Delete", cut.Row("Anna").Text());
        Assert.Equal("— Gustav Holm Compound Master Male 400 3 Yes Edit Delete", cut.Row("Gustav").Text());
        Assert.Equal(["Anna Berg", "Gustav Holm"], cut.Column(1));
        Assert.Equal("table-danger", cut.Row("Gustav").ClassName);
    }

    [Theory]
    [InlineData("#", "Gustav Holm")]
    [InlineData("Participant", "Anna Berg")]
    [InlineData("Bow Class", "Gustav Holm")]
    [InlineData("Age Class", "Anna Berg")]
    [InlineData("Gender", "Gustav Holm")]
    [InlineData("Score", "Gustav Holm")]
    [InlineData("X", "Gustav Holm")]
    [InlineData("DQ", "Anna Berg")]
    public async Task Results_CanBeSorted(string header, string first)
    {
        var cut = RenderPage(results: [_annaResult, _gustavResult]);

        await cut.SortByAsync(header);

        Assert.Equal(first, cut.Column(1)[0]);
    }

    [Theory]
    [InlineData("All bow classes", "Compound")]
    [InlineData("All genders", "Male")]
    public async Task Results_CanBeFiltered(string filter, string value)
    {
        var cut = RenderPage(results: [_annaResult, _gustavResult]);

        await cut.Filter(filter).SetAsync(value);

        Assert.Equal(["Gustav Holm"], cut.Column(1));
    }

    [Fact]
    public async Task ResultSearch_MatchesTheNameUntilCleared()
    {
        var cut = RenderPage(results: [_annaResult, _gustavResult]);

        await cut.Find("input[type=search]").TypeAsync("HOLM");
        Assert.Equal(["Gustav Holm"], cut.Column(1));

        await cut.Find("input[type=search]").TypeAsync("nobody");
        Assert.Contains("No results match the current filter.", cut.Markup, StringComparison.Ordinal);

        await cut.Button("✕ Clear").ClickAsync();
        Assert.Equal(2, cut.Column(1).Length);
    }

    [Fact]
    public async Task AddResult_SendsTheFormAndReloads()
    {
        var cut = RenderPage();
        await cut.Button("Add Result").ClickAsync();
        Assert.Equal("New Result", cut.Find(".card-title").Text());

        await cut.Field("Member").SetAsync(Bo.Id.ToString());
        await cut.Field("Bow Class").SetAsync("Traditional");
        await cut.Field("Age Class").SetAsync("Junior");
        await cut.Field("Gender").SetAsync("Male");
        await cut.Field("Total Score").SetAsync("510");
        await cut.Field("X Count").SetAsync("7");
        await cut.Field("Placement").SetAsync("2");
        await cut.Field("Notes").SetAsync("Windy");
        await cut.Find("#isDQ").SetAsync(true);
        Api.Returns(ResultsUrl, new[] { _annaResult });
        await cut.Find("form").SubmitAsync();

        var sent = Api.Sent<CompetitionResult>("POST /competition-results");
        Assert.Equal((Id, Bo.Id, null), (sent.CompetitionId, sent.MemberId, sent.ExternalParticipantId));
        Assert.Equal((BowClass.Traditional, AgeClass.Junior, Gender.Male), (sent.BowClass, sent.AgeClass, sent.Gender));
        Assert.Equal((510, 7, 2, "Windy", true), (sent.TotalScore, sent.XCount, sent.Placement, sent.Notes, sent.IsDisqualified));
        Assert.Empty(cut.FindAll("form"));
        Assert.Equal(["Anna Berg"], cut.Column(1));
    }

    [Fact]
    public async Task EnterResult_StartsFromTheRegistration()
    {
        var cut = RenderPage([_gustav]);
        await cut.Row("Gustav").Button("Enter Result").ClickAsync();

        await cut.Field("Total Score").SetAsync("480");
        await cut.Find("form").SubmitAsync();

        var sent = Api.Sent<CompetitionResult>("POST /competition-results");
        Assert.Equal((null, Gustav.Id, 480), (sent.MemberId, sent.ExternalParticipantId, sent.TotalScore));
        Assert.Equal((BowClass.Compound, AgeClass.Master, Gender.Male), (sent.BowClass, sent.AgeClass, sent.Gender));
    }

    [Fact]
    public async Task AddResult_OffersOnlyRegistrationsWithoutOne()
    {
        var cut = RenderPage([_anna, _gustav], [_annaResult]);
        await cut.Button("Add Result").ClickAsync();
        Assert.False(cut.Find("form").HasButton("Anna Berg"));

        await cut.Button("Gustav Holm").ClickAsync();
        await cut.Find("form").SubmitAsync();

        Assert.Equal(Gustav.Id, Api.Sent<CompetitionResult>("POST /competition-results").ExternalParticipantId);
    }

    [Fact]
    public async Task EditResult_KeepsWhatWasNotChanged()
    {
        var cut = RenderPage(results: [_annaResult]);
        await cut.Row("Anna").Button("Edit").ClickAsync();
        Assert.Equal("Edit Result", cut.Find(".card-title").Text());

        await cut.Field("X Count").SetAsync("13");
        await cut.Find("form").SubmitAsync();

        var sent = Api.Sent<CompetitionResult>($"PUT /competition-results/{_annaResult.Id}");
        Assert.Equal((_annaResult.Id, Id, Anna.Id, 560, 13, 1, "Shoot-off"),
            (sent.Id, sent.CompetitionId, sent.MemberId, sent.TotalScore, sent.XCount, sent.Placement, sent.Notes));
        Assert.Equal((BowClass.Barebow, AgeClass.Senior, Gender.Female, false),
            (sent.BowClass, sent.AgeClass, sent.Gender, sent.IsDisqualified));
    }

    [Fact]
    public async Task EditGuestResult_OpensOnTheGuest()
    {
        var cut = RenderPage(results: [_gustavResult]);

        await cut.Row("Gustav").Button("Edit").ClickAsync();

        Assert.True(cut.Find("#ptExternal").HasAttribute("checked"));
        Assert.Equal(Gustav.Id.ToString(), cut.Field("External Participant").GetAttribute("value"));
    }

    [Fact]
    public async Task MovingAResultFromAGuestToAMember_DropsTheGuest()
    {
        var cut = RenderPage(results: [_gustavResult]);
        await cut.Row("Gustav").Button("Edit").ClickAsync();

        await cut.Find("#ptMember").SetAsync("on");
        await cut.Field("Member").SetAsync(Bo.Id.ToString());
        await cut.Find("form").SubmitAsync();

        var sent = Api.Sent<CompetitionResult>($"PUT /competition-results/{_gustavResult.Id}");
        Assert.Equal((Bo.Id, null, true), (sent.MemberId, sent.ExternalParticipantId, sent.IsDisqualified));
    }

    [Fact]
    public async Task ResultForNobody_IsStoppedBeforeTheServer()
    {
        var cut = RenderPage();
        await cut.Button("Add Result").ClickAsync();
        await cut.Field("Member").SetAsync(Anna.Id.ToString());

        // Switching to guests without picking one must not send the member.
        await cut.Find("#ptExternal").SetAsync("on");
        await cut.Find("form").SubmitAsync();

        Assert.Equal("Please select a participant.", cut.Alert());
        Assert.Equal(0, Api.Count("POST /competition-results"));

        await cut.Find("#ptMember").SetAsync("on");
        Assert.NotNull(cut.Field("Member"));
        await cut.Button("Cancel").ClickAsync();
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public async Task RejectedResult_ShowsWhyAndKeepsTheForm()
    {
        Api.Fails($"PUT /competition-results/{_annaResult.Id}", "Score is too high.");
        var cut = RenderPage(results: [_annaResult]);
        await cut.Row("Anna").Button("Edit").ClickAsync();

        await cut.Find("form").SubmitAsync();

        Assert.Contains("Score is too high.", cut.Alert(), StringComparison.Ordinal);
        Assert.Single(cut.FindAll("form"));
    }

    [Fact]
    public async Task DeleteResult_AsksFirstAndShowsARefusal()
    {
        Api.Fails($"DELETE /competition-results/{_annaResult.Id}", "Results are published.");
        var cut = RenderPage(results: [_annaResult]);
        await cut.Row("Anna").Button("Delete").ClickAsync();
        Assert.Contains("Delete result for Anna Berg?", cut.Dialog().Text(), StringComparison.Ordinal);

        await cut.Dialog().Button("Delete").ClickAsync();

        Assert.Equal(1, Api.Count($"DELETE /competition-results/{_annaResult.Id}"));
        Assert.Contains("Results are published.", cut.Alert(), StringComparison.Ordinal);
    }
}
