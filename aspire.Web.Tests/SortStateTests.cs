namespace aspire.Web.Tests;

public class SortStateTests
{
    private sealed record Item(string? Name, int Score);

    private static readonly Item[] Items = [new("bo", 2), new(null, 3), new("Anna", 1)];

    private static SortState<Item> Build() => new SortState<Item>().Add("name", i => i.Name).Add("score", i => i.Score);

    private static IEnumerable<int> Scores(SortState<Item> sort) => sort.Apply(Items).Select(i => i.Score);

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

    private sealed record Row(int Id, bool Active, decimal? Amount, DateOnly? Paid, FeeStatus? Status, int? Place);

    private static readonly Row[] Rows =
    [
        new(1, true, 200m, new DateOnly(2026, 3, 1), FeeStatus.Paid, 2),
        new(2, false, null, null, null, null),
        new(3, true, 100m, new DateOnly(2026, 1, 1), FeeStatus.Unpaid, 1)
    ];

    private static IEnumerable<int> Ids(string column)
    {
        var sort = new SortState<Row>()
            .Add("active", r => r.Active)
            .Add("amount", r => r.Amount)
            .Add("paid", r => r.Paid)
            .Add("status", r => r.Status)
            .Add("place", r => r.Place)
            .Default(column);
        return sort.Apply(Rows).Select(r => r.Id);
    }

    [Theory]
    [InlineData("active", new[] { 2, 1, 3 })]
    [InlineData("amount", new[] { 2, 3, 1 })]
    [InlineData("paid", new[] { 2, 3, 1 })]
    [InlineData("status", new[] { 2, 3, 1 })]
    [InlineData("place", new[] { 2, 3, 1 })]
    public void EachKeyType_SortsWithMissingValuesFirst(string column, int[] expected) => Assert.Equal(expected, Ids(column));

    [Fact]
    public void NullableValues_BecomeTheMissingKey()
    {
        Assert.Null(((SortKey)(int?)null).Value);
        Assert.Null(((SortKey)(decimal?)null).Value);
        Assert.Null(((SortKey)(DateOnly?)null).Value);
        Assert.Null(SortKey.Text(null).Value);
        Assert.Equal(5, ((SortKey)(int?)5).Value);
    }

    [Fact]
    public void KeysOfDifferentTypes_AreAMistakeThatIsReported() =>
        Assert.Throws<InvalidOperationException>(() => SortKey.Compare(1, "one"));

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
