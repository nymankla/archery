using System.Collections.ObjectModel;
using Microsoft.Extensions.Logging;

namespace Archery.Mobile.Core.Tests;

/// <summary>Every screen's API calls go through RunAsync, so this is where failures become messages.</summary>
public class BaseViewModelTests
{
    private sealed class TestViewModel(ILogger logger) : BaseViewModel(logger)
    {
        public Task<bool> Run(Func<CancellationToken, Task> operation, CancellationToken ct = default) => RunAsync(operation, ct);

        public static bool Matches(string? search, params string?[] texts) => MatchesSearch(search, texts);

        public static void Replace(ObservableCollection<string> list, IEnumerable<string> items) => Show(list, items);
    }

    private static TestViewModel Build() => new(TestLogger.For<TestViewModel>());

    private static async Task AssertFailureMessage(Exception failure, string message)
    {
        var vm = Build();
        vm.IsRefreshing = true;

        Assert.False(await vm.Run(_ => Task.FromException(failure), TestContext.Current.CancellationToken));

        Assert.Equal(message, vm.ErrorMessage);
        Assert.True(vm.HasError);
        Assert.False(vm.HasNoError);
        Assert.True(vm.IsNotBusy);
        Assert.False(vm.IsRefreshing);
    }

    [Fact]
    public Task ExpiredSession_AsksForANewSignIn() => AssertFailureMessage(
        new ArcheryApiException(new ApiError(401, ["nope"])), "Your session has expired. Please sign in again.");

    // Also an HttpRequestException: the server's own message must win over the network one.
    [Fact]
    public Task RejectedRequest_ShowsTheServersMessage() => AssertFailureMessage(
        new ArcheryApiException(new ApiError(400, ["Name is required."])), "Name is required.");

    [Fact]
    public Task Timeout_SaysTheServerIsSlow() => AssertFailureMessage(
        new TaskCanceledException(), "The server took too long to respond.");

    [Fact]
    public Task NetworkFailure_SaysTheServerCannotBeReached() => AssertFailureMessage(
        new HttpRequestException("refused"), "Cannot reach the server. Check your connection and try again.");

    [Fact]
    public Task UnexpectedFailure_HidesTheDetails() => AssertFailureMessage(
        new InvalidOperationException("bug"), "Something went wrong.");

    [Fact]
    public async Task CallersOwnCancellation_IsNotAnError()
    {
        var vm = Build();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        Assert.False(await vm.Run(Task.FromCanceled, cts.Token));

        Assert.True(vm.HasNoError);
        Assert.True(vm.IsNotBusy);
    }

    [Fact]
    public async Task Success_ClearsThePreviousError()
    {
        var vm = Build();
        vm.ErrorMessage = "old";

        Assert.True(await vm.Run(_ => Task.CompletedTask, TestContext.Current.CancellationToken));

        Assert.True(vm.HasNoError);
    }

    [Fact]
    public async Task SecondCallWhileBusy_IsIgnored()
    {
        var vm = Build();
        var gate = new TaskCompletionSource();
        var first = vm.Run(_ => gate.Task, TestContext.Current.CancellationToken);
        var ran = false;

        Assert.False(vm.IsNotBusy);
        Assert.False(await vm.Run(_ => { ran = true; return Task.CompletedTask; }, TestContext.Current.CancellationToken));
        Assert.False(ran);

        gate.SetResult();
        Assert.True(await first);
        Assert.True(vm.IsNotBusy);
    }

    [Fact]
    public async Task OnAppearing_DoesNothingByDefault()
    {
        var vm = Build();

        await vm.OnAppearingAsync(TestContext.Current.CancellationToken);

        Assert.True(vm.IsNotBusy);
        Assert.Equal(string.Empty, vm.Title);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptySearch_MatchesEverything(string? search) => Assert.True(TestViewModel.Matches(search, "Anna", null));

    [Theory]
    [InlineData("ann", true)]
    [InlineData("  ANNA  ", true)]
    [InlineData("example.se", true)]
    [InlineData("bo", false)]
    public void Search_LooksInEveryTextTrimmedAndInAnyCase(string search, bool expected)
        => Assert.Equal(expected, TestViewModel.Matches(search, "Anna", null, "anna@example.se"));

    [Fact]
    public void Show_ReplacesWhatTheListHolds()
    {
        ObservableCollection<string> list = ["old"];

        TestViewModel.Replace(list, ["a", "b"]);

        Assert.Equal(["a", "b"], list);
    }
}
