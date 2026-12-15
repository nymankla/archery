using aspire.Web.Components.Shared;
using Bunit.TestDoubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace aspire.Web.Tests.Shared;

public class AuthSessionManagerTests : WebTest
{
    private readonly AccessTokenProvider _token = new();

    public AuthSessionManagerTests()
    {
        Services.AddSingleton(_token);
        JSInterop.SetupVoid("authSession.initialize", _ => true).SetVoidResult();
    }

    private IRenderedComponent<AuthSessionManager> RenderManager() => Render<AuthSessionManager>(p => p
        .Add(m => m.IdleTimeoutMinutes, 20)
        .Add(m => m.RefreshMinutes, 5));

    [Fact]
    public void FirstRender_StartsTheBrowserSideOnceWithTheIdleTimeout()
    {
        var cut = RenderManager();
        cut.Render();

        var call = JSInterop.VerifyInvoke("authSession.initialize");
        Assert.Equal(20, call.Arguments[1]);
    }

    [Fact]
    public void IdleTimeout_LogsOutWithAFullPageLoad()
    {
        RenderManager().Instance.OnIdleTimeout();

        var navigation = Services.GetRequiredService<BunitNavigationManager>();
        Assert.Equal("http://localhost/logout", navigation.Uri);
        Assert.True(navigation.History.First().Options.ForceLoad);
    }

    [Fact]
    public void RefreshedToken_IsUsedFromThenOn()
    {
        RenderManager().Instance.OnTokenRefreshed("new-token");

        Assert.Equal("new-token", _token.AccessToken);
    }

    [Fact]
    public async Task Dispose_StopsTheBrowserSide()
    {
        JSInterop.SetupVoid("authSession.dispose").SetVoidResult();
        RenderManager();

        await DisposeComponentsAsync();

        JSInterop.VerifyInvoke("authSession.dispose");
    }

    // The circuit is often gone already when the component is disposed.
    [Fact]
    public async Task Dispose_ToleratesALostConnection()
    {
        JSInterop.SetupVoid("authSession.dispose").SetException(new JSDisconnectedException("gone"));
        RenderManager();

        await DisposeComponentsAsync();

        JSInterop.VerifyInvoke("authSession.dispose");
    }
}
