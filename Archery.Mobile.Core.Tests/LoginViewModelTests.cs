namespace Archery.Mobile.Core.Tests;

public class LoginViewModelTests
{
    private static (LoginViewModel Vm, FakeAuthService Auth, FakeNavigationService Nav) Build()
    {
        var auth = new FakeAuthService();
        var nav = new FakeNavigationService();
        return (new LoginViewModel(auth, nav, TestLogger.For<LoginViewModel>()), auth, nav);
    }

    [Fact]
    public async Task StoredSession_GoesStraightToTheDashboard()
    {
        var (vm, auth, nav) = Build();
        auth.RestoreResult = true;

        await vm.OnAppearingAsync(TestContext.Current.CancellationToken);

        Assert.Equal([Routes.Dashboard], nav.Routes);
        Assert.Equal("Archery Club", vm.Title);
    }

    [Fact]
    public async Task NoStoredSession_StaysAndShowsTheSignInButton()
    {
        var (vm, _, nav) = Build();
        var states = new List<bool>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.IsNotRestoring))
            {
                states.Add(vm.IsNotRestoring);
            }
        };

        await vm.OnAppearingAsync(TestContext.Current.CancellationToken);

        Assert.Empty(nav.Routes);
        // Hidden while the session is checked, then back.
        Assert.Equal([false, true], states);
    }

    // A broken store must never block the sign-in button.
    [Fact]
    public async Task BrokenStore_StillShowsTheSignInButtonWithoutAnError()
    {
        var (vm, auth, nav) = Build();
        auth.RestoreThrows = new InvalidOperationException("Keystore is corrupt");

        await vm.OnAppearingAsync(TestContext.Current.CancellationToken);

        Assert.True(vm.IsNotRestoring);
        Assert.False(vm.HasError);
        Assert.Empty(nav.Routes);
    }

    [Fact]
    public async Task SignIn_GoesToTheDashboard()
    {
        var (vm, _, nav) = Build();

        await vm.SignInCommand.ExecuteAsync(null);

        Assert.Equal([Routes.Dashboard], nav.Routes);
        Assert.False(vm.HasError);
        Assert.True(vm.IsNotBusy);
    }

    [Fact]
    public async Task SignIn_CancelledSaysSoAndStays()
    {
        var (vm, auth, nav) = Build();
        auth.SignInResult = false;

        await vm.SignInCommand.ExecuteAsync(null);

        Assert.Empty(nav.Routes);
        Assert.Equal("Sign-in was cancelled.", vm.ErrorMessage);
        Assert.True(vm.IsNotBusy);
    }

    [Fact]
    public async Task SignIn_FailureIsReportedAndClearedByTheNextAttempt()
    {
        var (vm, auth, nav) = Build();
        auth.SignInThrows = new HttpRequestException("no route to host");

        await vm.SignInCommand.ExecuteAsync(null);

        // The rest of the message differs between debug and release builds.
        Assert.StartsWith("Could not sign in", vm.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(nav.Routes);
        Assert.True(vm.IsNotBusy);

        auth.SignInThrows = null;
        await vm.SignInCommand.ExecuteAsync(null);

        Assert.False(vm.HasError);
        Assert.Equal([Routes.Dashboard], nav.Routes);
    }
}
