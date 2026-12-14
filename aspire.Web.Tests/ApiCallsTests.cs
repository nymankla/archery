namespace aspire.Web.Tests;

public class ApiCallsTests
{
    static readonly ApiError Error = new(400, ["Name is required."]);

    [Fact]
    public async Task Success_GivesNoError()
    {
        Assert.Null(await Task.CompletedTask.TryAsync());
        Assert.Equal((5, null), await Task.FromResult(5).TryAsync());
    }

    [Fact]
    public async Task ApiFailure_BecomesTheError()
    {
        Assert.Same(Error, await Task.FromException(new ArcheryApiException(Error)).TryAsync());
        Assert.Equal((null, Error), await Task.FromException<string>(new ArcheryApiException(Error)).TryAsync());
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

        var (value, error) = await Task.FromException<string>(exception).TryAsync();
        Assert.Null(value);
        Assert.Equal(503, error?.StatusCode);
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
}
