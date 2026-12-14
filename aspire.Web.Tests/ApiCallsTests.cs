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

    // A bug isn't the server's answer, so it must not be shown as one.
    [Fact]
    public async Task OtherFailures_AreNotHidden()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Task.FromException(new InvalidOperationException()).TryAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => Task.FromException<int>(new InvalidOperationException()).TryAsync());
    }
}
