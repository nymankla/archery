using aspire.Web.Components.Pages;
using Microsoft.AspNetCore.Components.Forms;

namespace aspire.Web.Tests.Pages;

public class CompetitionsTests : WebTest
{
    private static readonly Competition Winter = new()
    {
        Id = Guid.NewGuid(),
        Name = "Winter Cup",
        Date = new DateOnly(2026, 2, 1),
        Location = "Sundsvall",
        RoundType = "WA 18m",
        Type = CompetitionType.Field,
        Description = "Indoor hall"
    };

    private static readonly Competition Autumn = new()
    {
        Id = Guid.NewGuid(),
        Name = "Autumn Open",
        Date = new DateOnly(2025, 9, 1),
        Location = "Range",
        RoundType = "900",
        Type = CompetitionType.Outdoor
    };

    private IRenderedComponent<Competitions> RenderPage(params Competition[] competitions)
    {
        Api.Returns("/competitions", competitions);
        return Render<Competitions>();
    }

    [Fact]
    public void List_IsNewestFirst()
    {
        var cut = RenderPage(Autumn, Winter);

        Assert.Equal(["Winter Cup", "Autumn Open"], cut.Column(0));
        Assert.Equal("Winter Cup 2026-02-01 Sundsvall WA 18m Field Edit Delete", cut.Row("Winter").Text());
        Assert.Equal($"/competitions/{Winter.Id}", cut.Row("Winter").QuerySelector("a")!.GetAttribute("href"));
    }

    [Fact]
    public void WhileLoading_SaysSo()
    {
        var gate = Api.Hold("GET /competitions");
        var cut = RenderPage();
        Assert.Contains("Loading...", cut.Markup, StringComparison.Ordinal);

        gate.SetResult();

        cut.WaitForAssertion(() => Assert.Contains("No competitions registered yet.", cut.Markup, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("Date")]
    [InlineData("Location")]
    [InlineData("Round")]
    [InlineData("Type")]
    public async Task Sorting_PutsTheSmallestFirst(string header)
    {
        var cut = RenderPage(Winter, Autumn);

        await cut.SortByAsync(header);

        Assert.Equal(["Autumn Open", "Winter Cup"], cut.Column(0));
    }

    [Fact]
    public async Task Add_SendsTheFormAndReloads()
    {
        var cut = RenderPage();
        await cut.Button("Add Competition").ClickAsync();
        Assert.Equal("New Competition", cut.Find(".card-title").Text());

        await cut.Field("Name").SetAsync("Spring Open");
        await cut.Field("Date").SetAsync("2026-04-05");
        await cut.Field("Location").SetAsync("Range");
        await cut.Field("Round Type").SetAsync("WA 70m");
        await cut.Field("Type").SetAsync("ThreeD");
        await cut.Field("Description").SetAsync("Bring lunch");
        Api.Returns("/competitions", new[] { Winter });
        await cut.Find("form").SubmitAsync();

        var sent = Api.Sent<Competition>("POST /competitions");
        Assert.Equal(("Spring Open", new DateOnly(2026, 4, 5), "Range", "WA 70m", CompetitionType.ThreeD, "Bring lunch"),
            (sent.Name, sent.Date, sent.Location, sent.RoundType, sent.Type, sent.Description));
        Assert.Empty(cut.FindAll("form"));
        Assert.Equal(["Winter Cup"], cut.Column(0));
    }

    [Fact]
    public async Task Edit_KeepsWhatWasNotChanged()
    {
        var cut = RenderPage(Winter);
        await cut.Row("Winter").Button("Edit").ClickAsync();
        Assert.Equal("Edit Competition", cut.Find(".card-title").Text());

        await cut.Field("Location").SetAsync("Umeå");
        await cut.Find("form").SubmitAsync();

        var sent = Api.Sent<Competition>($"PUT /competitions/{Winter.Id}");
        Assert.Equal((Winter.Id, Winter.Name, Winter.Date, "Umeå", Winter.RoundType, Winter.Type, Winter.Description),
            (sent.Id, sent.Name, sent.Date, sent.Location, sent.RoundType, sent.Type, sent.Description));
    }

    [Fact]
    public async Task RejectedSave_ShowsWhyAndKeepsTheForm()
    {
        Api.Fails("POST /competitions", "Name is required.");
        var cut = RenderPage();
        await cut.Button("Add Competition").ClickAsync();

        await cut.Find("form").SubmitAsync();

        Assert.Contains("Name is required.", cut.Alert(), StringComparison.Ordinal);

        await cut.Button("Cancel").ClickAsync();
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public async Task Delete_AsksFirstAndReloads()
    {
        var cut = RenderPage(Winter, Autumn);
        await cut.Row("Winter").Button("Delete").ClickAsync();
        Assert.Contains("Delete competition \"Winter Cup\"?", cut.Dialog().Text(), StringComparison.Ordinal);

        Api.Returns("/competitions", new[] { Autumn });
        await cut.Dialog().Button("Delete").ClickAsync();

        Assert.Equal(1, Api.Count($"DELETE /competitions/{Winter.Id}"));
        Assert.Equal(["Autumn Open"], cut.Column(0));
    }

    // The server imports an unknown type as Indoor without an error, so the text has to name the real ones.
    [Fact]
    public async Task ImportHelp_NamesTheRealTypes()
    {
        var cut = RenderPage();

        await cut.Button("Import").ClickAsync();

        Assert.Contains("(Indoor/Outdoor/ThreeD/Field)", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Import_UploadsTheFileAndReloads()
    {
        Api.Answers("POST /competitions/import", new ImportResult { Imported = 1 });
        var cut = RenderPage();
        await cut.Button("Import").ClickAsync();

        Api.Returns("/competitions", new[] { Winter });
        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("Name", "competitions.csv"));
        cut.WaitForAssertion(() => Assert.Equal(["Winter Cup"], cut.Column(0)));

        await cut.Button("Close").ClickAsync();
        Assert.False(cut.HasComponent<InputFile>());
    }
}
