using System.Text;
using aspire.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Forms;

namespace aspire.Web.Tests.Shared;

public class ImportPanelTests : WebTest
{
    private readonly List<(string Content, string Name)> _uploads = [];
    private readonly List<ImportResult> _imported = [];
    private ImportResult? _result = new() { Imported = 2, Updated = 1 };
    private Exception? _failure;
    private int _closed;

    private IRenderedComponent<ImportPanel> RenderPanel() => Render<ImportPanel>(p => p
        .Add(i => i.Title, "Import Things")
        .Add(i => i.ColumnHint, "Expected columns: Name")
        .Add(i => i.OnImport, (bytes, name) =>
        {
            _uploads.Add((Encoding.UTF8.GetString(bytes), name));
            return _failure is null ? Task.FromResult(_result) : Task.FromException<ImportResult?>(_failure);
        })
        .Add(i => i.OnImported, (ImportResult result) => _imported.Add(result))
        .Add(i => i.OnClose, () => _closed++));

    private static void Upload(IRenderedComponent<ImportPanel> cut) =>
        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("Name\nAnna", "things.csv"));

    [Fact]
    public void Upload_SendsTheFileAndShowsTheCounts()
    {
        var cut = RenderPanel();
        Assert.Contains("Expected columns: Name", cut.Markup, StringComparison.Ordinal);

        Upload(cut);

        cut.WaitForAssertion(() => Assert.Equal("2 new, 1 updated.", cut.Find(".alert-success").Text()));
        Assert.Equal([("Name\nAnna", "things.csv")], _uploads);
        Assert.Single(_imported);
    }

    [Fact]
    public void RejectedRows_AreListed()
    {
        _result = new ImportResult { Imported = 1, Errors = ["Row 2: Name is required.", "Row 5: Date is required."] };
        var cut = RenderPanel();

        Upload(cut);

        cut.WaitForAssertion(() => Assert.Equal(
            ["Row 2: Name is required.", "Row 5: Date is required."], cut.FindAll(".alert-warning li").Select(li => li.Text())));
    }

    [Fact]
    public void NoResult_IsReportedAndNotTreatedAsAnImport()
    {
        _result = null;
        var cut = RenderPanel();

        Upload(cut);

        cut.WaitForAssertion(() => Assert.Equal("Import failed — server returned an error.", cut.Alert()));
        Assert.Empty(_imported);
    }

    [Fact]
    public void FailedUpload_ShowsTheServersMessage()
    {
        _failure = new ArcheryApiException(new ApiError(400, ["The file has no rows."]));
        var cut = RenderPanel();

        Upload(cut);

        cut.WaitForAssertion(() => Assert.Contains("The file has no rows.", cut.Alert(), StringComparison.Ordinal));
        Assert.Empty(_imported);
    }

    private async Task<IRenderedComponent<ImportPanel>> ImportSheetAsync(string url)
    {
        var cut = RenderPanel();
        await cut.Find("input[type=text]").SetAsync(url);
        await cut.Button("Import Sheet").ClickAsync();
        return cut;
    }

    [Theory]
    [InlineData("https://docs.google.com/spreadsheets/d/abc-123/edit#gid=42", "42")]
    [InlineData("https://docs.google.com/spreadsheets/d/abc-123/edit?usp=sharing", "0")]
    public async Task GoogleSheet_IsFetchedAsCsvFromTheLinkedTab(string url, string tab)
    {
        Sheets.Csv = "Name\nBo";

        var cut = await ImportSheetAsync(url);

        Assert.Equal($"https://docs.google.com/spreadsheets/d/abc-123/export?format=csv&gid={tab}", Sheets.Requested?.AbsoluteUri);
        Assert.Equal([("Name\nBo", "import.csv")], _uploads);
        Assert.Equal("2 new, 1 updated.", cut.Find(".alert-success").Text());
        Assert.Single(_imported);
    }

    [Theory]
    [InlineData("")]
    [InlineData("https://example.com/sheet")]
    public async Task OtherUrls_AreRefusedWithoutFetchingAnything(string url)
    {
        var cut = await ImportSheetAsync(url);

        Assert.StartsWith("Invalid Google Sheets URL.", cut.Alert(), StringComparison.Ordinal);
        Assert.Null(Sheets.Requested);
        Assert.Empty(_uploads);
    }

    [Fact]
    public async Task UnreachableSheet_IsReported()
    {
        var cut = await ImportSheetAsync("https://docs.google.com/spreadsheets/d/private/edit");

        Assert.StartsWith("Failed to fetch sheet:", cut.Alert(), StringComparison.Ordinal);
        Assert.Empty(_uploads);
    }

    [Fact]
    public async Task SheetTheServerGivesNoResultFor_IsReported()
    {
        Sheets.Csv = "Name";
        _result = null;

        var cut = await ImportSheetAsync("https://docs.google.com/spreadsheets/d/abc/edit");

        Assert.Equal("Import failed — server returned an error.", cut.Alert());
    }

    [Fact]
    public async Task Close_TellsThePage()
    {
        await RenderPanel().Button("Close").ClickAsync();

        Assert.Equal(1, _closed);
    }
}
