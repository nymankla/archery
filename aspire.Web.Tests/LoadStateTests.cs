namespace aspire.Web.Tests;

public class LoadStateTests
{
    private static readonly ApiError Error = new(503, ["The server did not answer."]);
    private static readonly ApiError Later = new(500, ["Boom."]);

    [Fact]
    public void Loading_HasNoDataAndNoError()
    {
        LoadState<int[]> state = new Loading();

        Assert.Null(state.Data);
        Assert.Null(state.Error);
    }

    [Fact]
    public void AnAnswer_LoadsTheData()
    {
        LoadState<int[]> state = new Loading();

        state = state.After(new Fetched<int[]>([1, 2]));

        Assert.Equal([1, 2], Assert.IsType<Loaded<int[]>>(state.Value).Data);
        Assert.Equal([1, 2], Assert.IsType<int[]>(state.Data));
        Assert.Null(state.Error);
    }

    [Fact]
    public void AnAnswer_CanBeConverted()
    {
        LoadState<int[]> state = new Loading();

        state = state.After<int[]?>(new Fetched<int[]?>(null), data => data ?? []);

        Assert.Equal([], Assert.IsType<int[]>(state.Data));
    }

    [Fact]
    public void AFailedFirstLoad_HasOnlyTheError()
    {
        LoadState<int[]> state = new Loading();

        state = state.After(Error);

        Assert.Same(Error, state.Value);
        Assert.Same(Error, state.Error);
        Assert.Null(state.Data);
    }

    [Fact]
    public void AFailedRefresh_KeepsTheDataShownWithTheError()
    {
        LoadState<int[]> state = new Loaded<int[]>([1]);

        state = state.After(Error);

        Assert.IsType<Stale<int[]>>(state.Value);
        Assert.Equal([1], Assert.IsType<int[]>(state.Data));
        Assert.Same(Error, state.Error);
    }

    [Fact]
    public void ASecondFailedRefresh_KeepsTheSameDataWithTheNewError()
    {
        LoadState<int[]> state = new Stale<int[]>([1], Error);

        state = state.After(Later);

        Assert.Equal([1], Assert.IsType<int[]>(state.Data));
        Assert.Same(Later, state.Error);
    }

    [Fact]
    public void ASuccessfulRefresh_ClearsTheError()
    {
        LoadState<int[]> state = new Stale<int[]>([1], Error);

        state = state.After(new Fetched<int[]>([2]));

        Assert.Equal([2], Assert.IsType<int[]>(state.Data));
        Assert.Null(state.Error);
    }

    [Fact]
    public void AnEmptyAnswer_IsRejected() =>
        Assert.Throws<InvalidOperationException>(() => new LoadState<int>(new Loading()).After(default(ApiResult<int>)));
}
