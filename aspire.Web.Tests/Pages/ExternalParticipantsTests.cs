using aspire.Web.Components.Pages;
using Microsoft.AspNetCore.Components.Forms;

namespace aspire.Web.Tests.Pages;

public class ExternalParticipantsTests : WebTest
{
    private static readonly ExternalParticipant Gustav = new()
    {
        Id = Guid.NewGuid(),
        FirstName = "Gustav",
        LastName = "Holm",
        Email = "gustav@example.com",
        Phone = "070-2",
        ClubAffiliation = "Umeå BK"
    };

    private static readonly ExternalParticipant Ada = new() { Id = Guid.NewGuid(), FirstName = "Ada", LastName = "Ek" };

    private static readonly ExternalParticipant Olle = new()
    {
        Id = Guid.NewGuid(),
        FirstName = "Olle",
        LastName = "Lund",
        ClubAffiliation = "umeå bk"
    };

    private IRenderedComponent<ExternalParticipants> RenderPage(params ExternalParticipant[] guests)
    {
        Api.Returns("/external-participants", guests);
        return Render<ExternalParticipants>();
    }

    [Fact]
    public void List_ShowsGuestsByNameWithDashesForWhatIsMissing()
    {
        var cut = RenderPage(Gustav, Ada);

        Assert.Equal(["Ada Ek", "Gustav Holm"], cut.Column(0));
        Assert.Equal("Ada Ek — — — Edit Delete", cut.Row("Ada").Text());
        Assert.Equal("Gustav Holm gustav@example.com 070-2 Umeå BK Edit Delete", cut.Row("Gustav").Text());
        Assert.Contains("Showing 2 of 2 participants", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void WhileLoading_SaysSo()
    {
        var gate = Api.Hold("GET /external-participants");
        var cut = RenderPage();
        Assert.Contains("Loading...", cut.Markup, StringComparison.Ordinal);

        gate.SetResult();

        cut.WaitForAssertion(() => Assert.Contains("No external participants registered yet.", cut.Markup, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Email")]
    [InlineData("Phone")]
    [InlineData("Club")]
    public async Task Sorting_PutsMissingValuesFirst(string header)
    {
        var cut = RenderPage(Gustav, Ada);

        await cut.SortByAsync(header);

        Assert.Equal(["Ada Ek", "Gustav Holm"], cut.Column(0));

        await cut.SortByAsync(header);

        Assert.Equal(["Gustav Holm", "Ada Ek"], cut.Column(0));
    }

    [Theory]
    [InlineData("holm")]
    [InlineData("GUSTAV@")]
    [InlineData("umeå")]
    public async Task Search_MatchesNameEmailAndClub(string text)
    {
        var cut = RenderPage(Gustav, Ada);

        await cut.Find("input[type=search]").TypeAsync(text);

        Assert.Equal(["Gustav Holm"], cut.Column(0));
    }

    [Fact]
    public async Task ClubFilter_TreatsSpellingsThatDifferOnlyInCaseAsOneClub()
    {
        var cut = RenderPage(Gustav, Ada, Olle);
        Assert.Equal(2, cut.Filter("All clubs").QuerySelectorAll("option").Length);

        await cut.Filter("All clubs").SetAsync("Umeå BK");

        Assert.Equal(["Gustav Holm", "Olle Lund"], cut.Column(0));
    }

    [Fact]
    public async Task ClearFilters_BringsEveryoneBack()
    {
        var cut = RenderPage(Gustav, Ada);
        await cut.Find("input[type=search]").TypeAsync("nobody");
        Assert.Contains("No participants match the current filter.", cut.Markup, StringComparison.Ordinal);

        await cut.Button("Clear filters").ClickAsync();

        Assert.Equal(2, cut.Column(0).Length);
    }

    [Fact]
    public async Task Add_SendsTheFormAndReloads()
    {
        var cut = RenderPage();
        await cut.Button("Add Participant").ClickAsync();
        Assert.Equal("New Participant", cut.Find(".card-title").Text());

        await cut.Field("First Name").SetAsync("Cia");
        await cut.Field("Last Name").SetAsync("Dahl");
        await cut.Field("Phone").SetAsync("070-3");
        await cut.Field("Email").SetAsync("cia@example.com");
        await cut.Field("Club Affiliation").SetAsync("Other club");
        Api.Returns("/external-participants", new[] { Ada });
        await cut.Find("form").SubmitAsync();

        var sent = Api.Sent<ExternalParticipant>("POST /external-participants");
        Assert.Equal(("Cia Dahl", "070-3", "cia@example.com", "Other club"),
            (sent.FullName, sent.Phone, sent.Email, sent.ClubAffiliation));
        Assert.Empty(cut.FindAll("form"));
        Assert.Equal(["Ada Ek"], cut.Column(0));
    }

    [Fact]
    public async Task Edit_KeepsWhatWasNotChanged()
    {
        var cut = RenderPage(Gustav);
        await cut.Row("Gustav").Button("Edit").ClickAsync();
        Assert.Equal("Edit Participant", cut.Find(".card-title").Text());

        await cut.Field("Phone").SetAsync("070-9");
        await cut.Find("form").SubmitAsync();

        var sent = Api.Sent<ExternalParticipant>($"PUT /external-participants/{Gustav.Id}");
        Assert.Equal((Gustav.Id, Gustav.FullName, "070-9", Gustav.Email, Gustav.ClubAffiliation),
            (sent.Id, sent.FullName, sent.Phone, sent.Email, sent.ClubAffiliation));
    }

    [Fact]
    public async Task RejectedSave_ShowsWhyAndKeepsTheForm()
    {
        Api.Fails("POST /external-participants", "FirstName is required.");
        var cut = RenderPage();
        await cut.Button("Add Participant").ClickAsync();

        await cut.Find("form").SubmitAsync();

        Assert.Contains("FirstName is required.", cut.Alert(), StringComparison.Ordinal);

        await cut.Button("Cancel").ClickAsync();
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public async Task Delete_AsksFirstAndReloads()
    {
        var cut = RenderPage(Gustav, Ada);
        await cut.Row("Gustav").Button("Delete").ClickAsync();
        Assert.Contains("Delete Gustav Holm?", cut.Dialog().Text(), StringComparison.Ordinal);

        Api.Returns("/external-participants", new[] { Ada });
        await cut.Dialog().Button("Delete").ClickAsync();

        Assert.Equal(1, Api.Count($"DELETE /external-participants/{Gustav.Id}"));
        Assert.Equal(["Ada Ek"], cut.Column(0));
        Assert.Contains("Showing 1 of 1 participant<", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Import_UploadsTheFileAndReloads()
    {
        Api.Answers("POST /external-participants/import", new ImportResult { Imported = 1 });
        var cut = RenderPage();
        await cut.Button("Import").ClickAsync();

        Api.Returns("/external-participants", new[] { Ada });
        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("FirstName", "guests.csv"));
        cut.WaitForAssertion(() => Assert.Equal(["Ada Ek"], cut.Column(0)));

        await cut.Button("Close").ClickAsync();
        Assert.False(cut.HasComponent<InputFile>());
    }
}
