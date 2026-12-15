using aspire.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace aspire.Web.Tests.Shared;

public class ConfirmDialogTests : WebTest
{
    private sealed class Owner : IHandleEvent
    {
        public int Handled { get; private set; }

        public Task HandleEventAsync(EventCallbackWorkItem item, object? arg)
        {
            Handled++;
            return item.InvokeAsync(arg);
        }
    }

    private readonly Owner _owner = new();

    private IRenderedComponent<ConfirmDialog> RenderDialog() => Render<ConfirmDialog>(p => p.Add(d => d.Owner, _owner));

    [Fact]
    public void IsHiddenUntilShown() => Assert.Empty(RenderDialog().Markup.Trim());

    [Fact]
    public async Task Confirming_ClosesAndRunsTheActionOnTheOwner()
    {
        var ran = 0;
        var cut = RenderDialog();
        await cut.InvokeAsync(() => cut.Instance.Show("Remove Anna?", () => { ran++; return Task.CompletedTask; }, "Remove"));
        Assert.Contains("Remove Anna?", cut.Dialog().Text(), StringComparison.Ordinal);
        Assert.Contains("Confirm Delete", cut.Dialog().Text(), StringComparison.Ordinal);

        await cut.Button("Remove").ClickAsync();

        Assert.Equal((1, 1), (ran, _owner.Handled));
        Assert.Empty(cut.FindAll(".modal"));
    }

    [Fact]
    public async Task Cancelling_ClosesWithoutRunningTheAction()
    {
        var ran = false;
        var cut = RenderDialog();
        await cut.InvokeAsync(() => cut.Instance.Show("Sure?", () => { ran = true; return Task.CompletedTask; }));

        await cut.Button("Cancel").ClickAsync();

        Assert.False(ran);
        Assert.Empty(cut.FindAll(".modal"));
    }
}
