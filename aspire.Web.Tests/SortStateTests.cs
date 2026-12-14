namespace aspire.Web.Tests;

public class SortStateTests
{
    sealed record Item(string? Name, int Score);

    static readonly Item[] Items = [new("bo", 2), new(null, 3), new("Anna", 1)];

    static SortState<Item> Build() => new SortState<Item>().Add("name", i => i.Name).Add("score", i => i.Score);

    static IEnumerable<int> Scores(SortState<Item> sort) => sort.Apply(Items).Select(i => i.Score);

    [Fact]
    public void WithoutAColumn_KeepsTheOrder() => Assert.Equal([2, 3, 1], Scores(Build()));

    [Fact]
    public void UnknownColumn_KeepsTheOrder() => Assert.Equal([2, 3, 1], Scores(Build().Default("missing")));

    [Fact]
    public void Text_IgnoresCaseAndPutsMissingValuesFirst() => Assert.Equal([3, 1, 2], Scores(Build().Default("NAME")));

    [Fact]
    public void Descending_ReversesTheOrder() => Assert.Equal([3, 2, 1], Scores(Build().Default("score", ascending: false)));

    [Fact]
    public void TwoMissingValues_CountAsEqual()
        => Assert.Equal([1, 2], Build().Default("name").Apply([new(null, 1), new(null, 2)]).Select(i => i.Score));

    [Fact]
    public void Toggle_FlipsTheSameColumnAndResetsForAnother()
    {
        var sort = Build().Default("name");

        sort.Toggle("Name");
        Assert.False(sort.Ascending);

        sort.Toggle("score");
        Assert.Equal(("score", true), (sort.Column, sort.Ascending));
    }
}
