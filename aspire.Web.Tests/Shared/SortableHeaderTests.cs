using aspire.Web.Components.Shared;

namespace aspire.Web.Tests.Shared;

public class SortableHeaderTests : WebTest
{
    [Theory]
    [InlineData(null, true, "none", "↕")]
    [InlineData("other", true, "none", "↕")]
    [InlineData("NAME", true, "ascending", "▲")]
    [InlineData("name", false, "descending", "▼")]
    public void ShowsTheSortDirection(string? active, bool ascending, string ariaSort, string indicator)
    {
        var cut = Render<SortableHeader>(p => p
            .Add(h => h.Column, "name").Add(h => h.Title, "Name")
            .Add(h => h.ActiveColumn, active).Add(h => h.Ascending, ascending));

        Assert.Equal(ariaSort, cut.Find("th").GetAttribute("aria-sort"));
        Assert.Equal($"Name {indicator}", cut.Find("th").Text());
    }

    [Fact]
    public async Task Click_PassesTheColumn()
    {
        string? sorted = null;
        var cut = Render<SortableHeader>(p => p
            .Add(h => h.Column, "name").Add(h => h.Title, "Name").Add(h => h.OnSort, (string column) => sorted = column));

        await cut.Find("th").ClickAsync();

        Assert.Equal("name", sorted);
    }
}
