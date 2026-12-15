namespace aspire.Web.Tests;

public class ApiCallsTests
{
    private static readonly ApiError Error = new(400, ["Name is required."]);

    [Fact]
    public async Task Success_GivesNoError()
    {
        Assert.Null(await Task.CompletedTask.TryAsync());
        Assert.Equal(new Fetched<int>(5), (await Task.FromResult(5).TryAsync()).Value);
    }

    [Fact]
    public async Task ApiFailure_BecomesTheError()
    {
        Assert.Same(Error, await Task.FromException(new ArcheryApiException(Error)).TryAsync());
        Assert.Same(Error, (await Task.FromException<string>(new ArcheryApiException(Error)).TryAsync()).Value);
    }

    public static TheoryData<string, Exception> NoAnswer => new()
    {
        { "no connection", new HttpRequestException("Connection refused") },
        { "HttpClient timeout", new TaskCanceledException("timeout", new TimeoutException()) },
        { "resilience timeout", new Polly.Timeout.TimeoutRejectedException() },
        { "open circuit", new Polly.CircuitBreaker.BrokenCircuitException() }
    };

    [Theory]
    [MemberData(nameof(NoAnswer), DisableDiscoveryEnumeration = true)]
    public async Task ServerThatDoesNotAnswer_BecomesAnErrorToo(string cause, Exception exception)
    {
        Assert.NotEmpty(cause);
        Assert.Equal("The server did not answer.", (await Task.FromException(exception).TryAsync())?.Summary);

        var result = await Task.FromException<string>(exception).TryAsync();
        Assert.Equal(503, Assert.IsType<ApiError>(result.Value).StatusCode);
    }

    [Fact]
    public async Task Cancellation_IsNotAnError() =>
        await Assert.ThrowsAsync<TaskCanceledException>(() => Task.FromException(new TaskCanceledException()).TryAsync());

    // A bug isn't the server's answer, so it must not be shown as one.
    [Fact]
    public async Task OtherFailures_AreNotHidden()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Task.FromException(new InvalidOperationException()).TryAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => Task.FromException<int>(new InvalidOperationException()).TryAsync());
    }

    [Fact]
    public void OnSuccess_UsesTheValueAndReturnsNoError()
    {
        ApiResult<int> result = new Fetched<int>(5);
        var used = 0;

        Assert.Null(result.OnSuccess(v => used = v));
        Assert.Equal(5, used);
    }

    [Fact]
    public void OnSuccess_PassesAnEmptyAnswerOnAsNull()
    {
        ApiResult<string?> result = new Fetched<string?>(null);
        var used = "not called";

        Assert.Null(result.OnSuccess(v => used = v));
        Assert.Null(used);
    }

    [Fact]
    public void OnSuccess_ReturnsTheErrorWithoutUsingAValue()
    {
        ApiResult<int> result = Error;
        var called = false;

        Assert.Same(Error, result.OnSuccess(_ => called = true));
        Assert.False(called);
    }

    [Fact]
    public void OnSuccess_RejectsAnEmptyResult() =>
        Assert.Throws<InvalidOperationException>(() => default(ApiResult<int>).OnSuccess(_ => { }));
}
