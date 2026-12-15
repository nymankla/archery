using aspire.Web.Components.Pages;

namespace aspire.Web.Tests.Pages;

public class MemberDetailTests : WebTest
{
    private static readonly Guid Id = Guid.NewGuid();

    private static MembershipFee Fee(int year, decimal amount, FeeStatus status, DateOnly? paid = null) => new()
    {
        Id = Guid.NewGuid(),
        MemberId = Id,
        Year = year,
        Amount = amount,
        Status = status,
        DueDate = new DateOnly(year, 3, 31),
        PaidDate = paid
    };

    private readonly MembershipFee _old = Fee(2024, 400, FeeStatus.Paid, new DateOnly(2024, 2, 1));
    private readonly MembershipFee _new = Fee(2025, 500, FeeStatus.Partial);

    private static readonly string FeesUrl = $"/membership-fees/member/{Id}";

    private IRenderedComponent<MemberDetail> RenderPage(Member member, params MembershipFee[] fees)
    {
        Api.Returns($"/members/{Id}", member);
        Api.Returns(FeesUrl, fees);
        return Render<MemberDetail>(p => p.Add(d => d.Id, Id));
    }

    private static Member Anna() => new() { Id = Id, FirstName = "Anna", LastName = "Berg", Email = "anna@example.com" };

    [Fact]
    public void ShowsTheMemberAndDashesForWhatIsMissing()
    {
        var cut = RenderPage(Anna());

        Assert.Equal("Anna Berg", cut.Find("h1").Text());
        var values = cut.FindAll("dd").Select(d => d.Text()).ToArray();
        Assert.Equal(["anna@example.com", "—", "—", "—"], values[..4]);
        Assert.Equal("Active", values[^1]);
        Assert.Contains("No fees recorded.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void InactiveMember_IsMarked() =>
        Assert.Equal("Inactive", RenderPage(new Member { Id = Id, IsActive = false }).FindAll("dd")[^1].Text());

    [Fact]
    public void WhileLoading_SaysSo()
    {
        var gate = Api.Hold($"GET /members/{Id}");
        var cut = RenderPage(Anna());
        Assert.Contains("Loading...", cut.Markup, StringComparison.Ordinal);

        gate.SetResult();

        cut.WaitForAssertion(() => Assert.Contains("No fees recorded.", cut.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void Fees_AreNewestFirstWithAColourPerStatus()
    {
        var cut = RenderPage(Anna(), _old, _new, Fee(2023, 300, FeeStatus.Unpaid));

        Assert.Equal(["2025", "2024", "2023"], cut.Column(0));
        Assert.Equal(["—", "2024-02-01", "—"], cut.Column(3));
        Assert.Contains("bg-warning", cut.Row("2025").QuerySelector(".badge")!.ClassName, StringComparison.Ordinal);
        Assert.Contains("bg-success", cut.Row("2024-02-01").QuerySelector(".badge")!.ClassName, StringComparison.Ordinal);
        Assert.Contains("bg-danger", cut.Row("2023").QuerySelector(".badge")!.ClassName, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Year", "2024")]
    [InlineData("Amount", "2024")]
    [InlineData("Due Date", "2024")]
    [InlineData("Paid Date", "2025")]
    [InlineData("Status", "2024")]
    public async Task Sorting_PutsTheSmallestFirst(string header, string first)
    {
        var cut = RenderPage(Anna(), _new, _old);

        await cut.SortByAsync(header);

        Assert.Equal(first, cut.Column(0)[0]);
    }

    [Fact]
    public async Task AddFee_SendsTheFormForThisMemberAndReloads()
    {
        var cut = RenderPage(Anna());
        await cut.Button("Add Fee").ClickAsync();
        Assert.Equal("New Fee", cut.Find(".card-title").Text());

        await cut.Field("Year").SetAsync("2025");
        await cut.Field("Amount").SetAsync("450");
        await cut.Field("Due Date").SetAsync("2025-04-30");
        await cut.Field("Status").SetAsync("Paid");
        await cut.Field("Paid Date").SetAsync("2025-04-01");
        Api.Returns(FeesUrl, new[] { _new });
        await cut.Find("form").SubmitAsync();

        var sent = Api.Sent<MembershipFee>("POST /membership-fees");
        Assert.Equal((Id, 2025, 450m, FeeStatus.Paid), (sent.MemberId, sent.Year, sent.Amount, sent.Status));
        Assert.Equal((new DateOnly(2025, 4, 30), new DateOnly(2025, 4, 1)), (sent.DueDate, sent.PaidDate));
        Assert.Empty(cut.FindAll("form"));
        Assert.Equal(["2025"], cut.Column(0));
    }

    [Fact]
    public async Task EditFee_KeepsWhatWasNotChanged()
    {
        var cut = RenderPage(Anna(), _old);
        await cut.Row("2024").Button("Edit").ClickAsync();
        Assert.Equal("Edit Fee", cut.Find(".card-title").Text());

        await cut.Field("Amount").SetAsync("425");
        await cut.Find("form").SubmitAsync();

        var sent = Api.Sent<MembershipFee>($"PUT /membership-fees/{_old.Id}");
        Assert.Equal((_old.Id, Id, 2024, 425m, FeeStatus.Paid), (sent.Id, sent.MemberId, sent.Year, sent.Amount, sent.Status));
        Assert.Equal((_old.DueDate, _old.PaidDate), (sent.DueDate, sent.PaidDate));
    }

    [Fact]
    public async Task RejectedFee_ShowsWhyAndKeepsTheForm()
    {
        Api.Fails("POST /membership-fees", "The member already has a fee for that year.");
        var cut = RenderPage(Anna());
        await cut.Button("Add Fee").ClickAsync();

        await cut.Find("form").SubmitAsync();

        Assert.Contains("The member already has a fee for that year.", cut.Alert(), StringComparison.Ordinal);

        await cut.Button("Cancel").ClickAsync();
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public async Task DeleteFee_AsksFirstAndReloads()
    {
        var cut = RenderPage(Anna(), _old);
        await cut.Row("2024").Button("Delete").ClickAsync();
        Assert.Contains("Delete 2024 fee", cut.Dialog().Text(), StringComparison.Ordinal);

        Api.Returns(FeesUrl, Array.Empty<MembershipFee>());
        await cut.Dialog().Button("Delete").ClickAsync();

        Assert.Equal(1, Api.Count($"DELETE /membership-fees/{_old.Id}"));
        Assert.Contains("No fees recorded.", cut.Markup, StringComparison.Ordinal);
    }
}
