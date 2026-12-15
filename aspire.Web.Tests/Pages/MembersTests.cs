using aspire.Web.Components.Pages;
using Microsoft.AspNetCore.Components.Forms;

namespace aspire.Web.Tests.Pages;

public class MembersTests : WebTest
{
    private static readonly Member Anna = new()
    {
        Id = Guid.NewGuid(),
        FirstName = "Anna",
        LastName = "Berg",
        Email = "anna@example.com",
        Phone = "070-2",
        Address = "Road 1",
        Personnummer = "199005170000",
        DateOfBirth = new DateOnly(1990, 5, 17),
        JoinDate = new DateOnly(2020, 1, 2),
        PreferredBowClass = BowClass.Barebow
    };

    private static readonly Member Bo = new()
    {
        Id = Guid.NewGuid(),
        FirstName = "Bo",
        LastName = "Ek",
        Phone = "070-1",
        JoinDate = new DateOnly(2018, 1, 2),
        IsActive = false,
        PreferredBowClass = BowClass.Compound
    };

    private IRenderedComponent<Members> RenderPage(params Member[] members)
    {
        Api.Returns("/members", members);
        return Render<Members>();
    }

    [Fact]
    public void List_ShowsEveryMemberByName()
    {
        var cut = RenderPage(Bo, Anna);

        Assert.Equal(["Anna Berg", "Bo Ek"], cut.Column(0));
        Assert.Equal("Anna Berg anna@example.com 070-2 Barebow 2020-01-02 Active Edit Delete", cut.Row("Anna").Text());
        Assert.Contains("Inactive", cut.Row("Bo").Text(), StringComparison.Ordinal);
        Assert.Equal($"/members/{Anna.Id}", cut.Row("Anna").QuerySelector("a")!.GetAttribute("href"));
        Assert.Contains("Showing 2 of 2 members", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void WhileLoading_SaysSo()
    {
        var gate = Api.Hold("GET /members");
        var cut = RenderPage(Anna);
        Assert.Contains("Loading...", cut.Markup, StringComparison.Ordinal);

        gate.SetResult();

        cut.WaitForAssertion(() => Assert.Single(cut.Column(0)));
    }

    [Fact]
    public void NoMembers_SaysSo() =>
        Assert.Contains("No members registered yet.", RenderPage().Markup, StringComparison.Ordinal);

    [Theory]
    [InlineData("Email", "Bo Ek")]
    [InlineData("Phone", "Bo Ek")]
    [InlineData("Bow Class", "Bo Ek")]
    [InlineData("Join Date", "Bo Ek")]
    [InlineData("Status", "Bo Ek")]
    public async Task Sorting_PutsTheSmallestFirstThenFlips(string header, string first)
    {
        var cut = RenderPage(Anna, Bo);

        await cut.SortByAsync(header);
        Assert.Equal(first, cut.Column(0)[0]);

        await cut.SortByAsync(header);
        Assert.Equal(first, cut.Column(0)[^1]);
    }

    [Theory]
    [InlineData("BERG", "Anna Berg")]
    [InlineData("anna@", "Anna Berg")]
    [InlineData("ek", "Bo Ek")]
    public async Task Search_MatchesNameAndEmail(string text, string match)
    {
        var cut = RenderPage(Anna, Bo);

        await cut.Find("input[type=search]").TypeAsync(text);

        Assert.Equal([match], cut.Column(0));
    }

    [Theory]
    [InlineData("All statuses", "active", "Anna Berg")]
    [InlineData("All statuses", "inactive", "Bo Ek")]
    [InlineData("All bow classes", "Compound", "Bo Ek")]
    public async Task Filter_NarrowsTheList(string filter, string value, string match)
    {
        var cut = RenderPage(Anna, Bo);

        await cut.Filter(filter).SetAsync(value);

        Assert.Equal([match], cut.Column(0));
        Assert.Contains("Showing 1 of 2 members", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChoosingAllBowClassesAgain_BringsEveryoneBack()
    {
        var cut = RenderPage(Anna, Bo);
        await cut.Filter("All bow classes").SetAsync("Compound");

        await cut.Filter("All bow classes").SetAsync("");

        Assert.Equal(2, cut.Column(0).Length);
    }

    [Fact]
    public async Task ClearFilters_BringsEveryoneBack()
    {
        var cut = RenderPage(Anna, Bo);
        await cut.Filter("All statuses").SetAsync("active");
        await cut.Filter("All bow classes").SetAsync("Compound");
        Assert.Contains("No members match the current filter.", cut.Markup, StringComparison.Ordinal);

        await cut.Button("Clear filters").ClickAsync();

        Assert.Equal(2, cut.Column(0).Length);
        Assert.DoesNotContain(cut.FindAll("button"), b => b.Text() == "✕");
    }

    [Fact]
    public async Task Add_SendsTheFormAndReloads()
    {
        var cut = RenderPage();
        await cut.Button("Add Member").ClickAsync();
        Assert.Equal("New Member", cut.Find(".card-title").Text());

        await cut.Field("First Name").SetAsync("Cia");
        await cut.Field("Last Name").SetAsync("Dahl");
        await cut.Field("Address").SetAsync("Road 2");
        await cut.Field("Phone").SetAsync("070-3");
        await cut.Field("Email").SetAsync("cia@example.com");
        await cut.Field("Personnummer").SetAsync("200001010000");
        await cut.Field("Date of Birth").SetAsync("2000-01-01");
        await cut.Field("Join Date").SetAsync("2026-02-03");
        await cut.Field("Bow Class").SetAsync("Traditional");
        await cut.Find("#isActive").SetAsync(false);
        Api.Returns("/members", new[] { Anna });
        await cut.Find("form").SubmitAsync();

        var sent = Api.Sent<Member>("POST /members");
        Assert.Equal(("Cia Dahl", "Road 2", "070-3", "cia@example.com", "200001010000"),
            (sent.FullName, sent.Address, sent.Phone, sent.Email, sent.Personnummer));
        Assert.Equal((new DateOnly(2000, 1, 1), new DateOnly(2026, 2, 3)), (sent.DateOfBirth, sent.JoinDate));
        Assert.Equal((BowClass.Traditional, false), (sent.PreferredBowClass, sent.IsActive));
        Assert.Empty(cut.FindAll("form"));
        Assert.Equal(["Anna Berg"], cut.Column(0));
    }

    [Fact]
    public async Task Edit_SendsTheWholeMemberWithTheChange()
    {
        var cut = RenderPage(Anna);
        await cut.Row("Anna").Button("Edit").ClickAsync();
        Assert.Equal("Edit Member", cut.Find(".card-title").Text());

        await cut.Field("Last Name").SetAsync("Holm");
        Assert.Equal(["Anna Berg"], cut.Column(0)); // The list keeps the saved name until the server has accepted the new one.
        await cut.Find("form").SubmitAsync();

        var sent = Api.Sent<Member>($"PUT /members/{Anna.Id}");
        Assert.Equal((Anna.Id, "Anna Holm", Anna.Address, Anna.Phone, Anna.Email, Anna.Personnummer),
            (sent.Id, sent.FullName, sent.Address, sent.Phone, sent.Email, sent.Personnummer));
        Assert.Equal((Anna.DateOfBirth, Anna.JoinDate, Anna.IsActive, Anna.PreferredBowClass),
            (sent.DateOfBirth, sent.JoinDate, sent.IsActive, sent.PreferredBowClass));
    }

    [Fact]
    public async Task EditingAnInactiveMember_KeepsThemInactive()
    {
        var cut = RenderPage(Bo);
        await cut.Row("Bo").Button("Edit").ClickAsync();

        await cut.Find("form").SubmitAsync();

        Assert.False(Api.Sent<Member>($"PUT /members/{Bo.Id}").IsActive);
    }

    [Fact]
    public async Task RejectedSave_ListsTheErrorsAndKeepsTheForm()
    {
        Api.Fails("POST /members", "FirstName is required.", "LastName is required.");
        var cut = RenderPage();
        await cut.Button("Add Member").ClickAsync();

        await cut.Find("form").SubmitAsync();

        Assert.Equal(["FirstName is required.", "LastName is required."], cut.FindAll("form .alert-danger li").Select(li => li.Text()));
        Assert.Equal(1, Api.Count("GET /members"));

        await cut.Button("Cancel").ClickAsync();
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public async Task Delete_AsksFirstAndReloads()
    {
        var cut = RenderPage(Anna, Bo);
        await cut.Row("Anna").Button("Delete").ClickAsync();
        Assert.Contains("Delete member Anna Berg? Their fees, competition results and training attendance are deleted too.",
            cut.Dialog().Text(), StringComparison.Ordinal);
        Assert.Equal(0, Api.Count($"DELETE /members/{Anna.Id}"));

        Api.Returns("/members", new[] { Bo });
        await cut.Dialog().Button("Delete").ClickAsync();

        Assert.Equal(1, Api.Count($"DELETE /members/{Anna.Id}"));
        Assert.Equal(["Bo Ek"], cut.Column(0));
    }

    [Fact]
    public async Task RefusedDelete_ShowsWhyUntilClosed()
    {
        Api.Fails($"DELETE /members/{Anna.Id}", "Anna is the only admin.");
        var cut = RenderPage(Anna);
        await cut.Row("Anna").Button("Delete").ClickAsync();
        await cut.Dialog().Button("Delete").ClickAsync();
        Assert.Contains("Anna is the only admin.", cut.Alert(), StringComparison.Ordinal);

        await cut.Find(".btn-close").ClickAsync();

        Assert.Empty(cut.FindAll(".alert-danger"));
    }

    [Theory]
    [InlineData("Export CSV", "csv")]
    [InlineData("Export Excel", "xlsx")]
    public async Task Export_SavesTheFileInTheBrowser(string button, string format)
    {
        AllowDownloads();
        Api.ReturnsFile($"/members/export?format={format}", $"members.{format}", [1, 2, 3]);

        await RenderPage(Anna).Button(button).ClickAsync();

        Assert.Equal([($"members.{format}", Convert.ToBase64String([1, 2, 3]))], SavedFiles);
    }

    [Fact]
    public async Task FailedExport_ShowsWhyAndSavesNothing()
    {
        Api.Fails("GET /members/export?format=csv", "Export is turned off.");
        var cut = RenderPage(Anna);

        await cut.Button("Export CSV").ClickAsync();

        Assert.Contains("Export is turned off.", cut.Alert(), StringComparison.Ordinal);
        Assert.Empty(SavedFiles);
        Assert.False(cut.Button("Export CSV").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Import_UploadsTheFileAndReloads()
    {
        Api.Answers("POST /members/import", new ImportResult { Imported = 1 });
        var cut = RenderPage();
        await cut.Button("Import").ClickAsync();

        Api.Returns("/members", new[] { Anna });
        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("FirstName", "members.csv"));
        cut.WaitForAssertion(() => Assert.Equal(["Anna Berg"], cut.Column(0)));
        Assert.Contains("1 new, 0 updated.", cut.Markup, StringComparison.Ordinal);

        await cut.Button("Close").ClickAsync();
        Assert.False(cut.HasComponent<InputFile>());
    }
}
