using aspire.Web.Components.Pages;

namespace aspire.Web.Tests.Pages;

public class FeeOverviewTests : WebTest
{
    private static readonly int Year = DateTime.Today.Year;
    private static readonly string Url = $"/membership-fees/overview?year={Year}";

    private static MemberFeeOverview Fee(string name, FeeStatus? status, decimal amount = 500, int born = 1990) => new()
    {
        MemberId = Guid.NewGuid(),
        FirstName = name,
        LastName = "X",
        Email = $"{name}@example.com",
        FeeId = status is null ? null : Guid.NewGuid(),
        Status = status,
        Amount = status is null ? null : amount,
        DueDate = status is null ? null : new DateOnly(Year, 3, 31),
        PaidDate = status is FeeStatus.Paid ? new DateOnly(Year, 2, 1) : null,
        DateOfBirth = new DateOnly(born, 6, 1)
    };

    private readonly MemberFeeOverview _paid = Fee("Anna", FeeStatus.Paid, 700);
    private readonly MemberFeeOverview _unpaid = Fee("Bo", FeeStatus.Unpaid, 600);
    private readonly MemberFeeOverview _partial = Fee("Cia", FeeStatus.Partial);
    private readonly MemberFeeOverview _none = Fee("Dan", null);

    private IRenderedComponent<FeeOverview> RenderPage(params MemberFeeOverview[] rows)
    {
        Api.Returns(Url, rows);
        return Render<FeeOverview>();
    }

    private IRenderedComponent<FeeOverview> RenderAll() => RenderPage(_none, _partial, _unpaid, _paid);

    [Fact]
    public void Summary_CountsEachStatus()
    {
        var cut = RenderAll();

        Assert.Equal(["4", "1", "2", "1"], cut.FindAll(".fs-4").Select(e => e.Text()));
        Assert.Equal(["Anna X", "Bo X", "Cia X", "Dan X"], cut.Column(0));
        Assert.Equal(["Paid", "Unpaid", "Partial", "No fee"], cut.Column(2));
        Assert.Equal(["700", "600", "500", "—"], cut.Column(3));
        Assert.Equal([$"{Year}-02-01", "—", "—", "—"], cut.Column(5));
    }

    [Fact]
    public void Actions_DependOnTheStatus()
    {
        var cut = RenderAll();

        Assert.False(cut.Row("Anna").HasButton("Mark paid"));
        Assert.True(cut.Row("Bo").HasButton("Mark paid"));
        Assert.True(cut.Row("Cia").HasButton("Mark paid"));
        Assert.True(cut.Row("Dan").HasButton("Create"));
        Assert.False(cut.Row("Dan").HasButton("Delete"));
    }

    [Fact]
    public void WhileLoading_SaysSo()
    {
        var gate = Api.Hold($"GET {Url}");
        var cut = RenderPage();
        Assert.Contains("Loading...", cut.Markup, StringComparison.Ordinal);

        gate.SetResult();

        cut.WaitForAssertion(() => Assert.Contains("No rows match the current filter.", cut.Markup, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("All", new[] { "Anna X", "Bo X", "Cia X", "Dan X" })]
    [InlineData("Paid", new[] { "Anna X" })]
    [InlineData("Unpaid / Partial", new[] { "Bo X", "Cia X" })]
    [InlineData("No fee", new[] { "Dan X" })]
    public async Task StatusButtons_FilterTheList(string button, string[] names)
    {
        var cut = RenderAll();

        await cut.Button(button).ClickAsync();

        Assert.Equal(names, cut.Column(0));
        Assert.Contains("btn-primary", cut.Button(button).ClassName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_MatchesNameAndEmailUntilCleared()
    {
        var cut = RenderAll();

        await cut.Find("input[type=search]").TypeAsync("BO@");
        Assert.Equal(["Bo X"], cut.Column(0));

        await cut.Button("✕ Clear search").ClickAsync();
        Assert.Equal(4, cut.Column(0).Length);
    }

    [Theory]
    [InlineData("Email", "Anna X")]
    [InlineData("Status", "Dan X")]
    [InlineData("Amount", "Dan X")]
    [InlineData("Due", "Dan X")]
    [InlineData("Paid", "Bo X")]
    public async Task Sorting_PutsTheSmallestFirst(string header, string first)
    {
        var cut = RenderPage(_paid, _unpaid, _none);

        await cut.SortByAsync(header);

        Assert.Equal(first, cut.Column(0)[0]);
    }

    [Fact]
    public async Task ChangingTheYear_LoadsThatYear()
    {
        var cut = RenderAll();
        Api.Returns($"/membership-fees/overview?year={Year - 1}", new[] { _paid });

        await cut.Filter($"{Year + 1}").SetAsync($"{Year - 1}");

        Assert.Equal(["Anna X"], cut.Column(0));
    }

    [Fact]
    public async Task Create_MakesAnUnpaidFeeWithTheDefaults()
    {
        var cut = RenderPage(_none);

        Api.Returns(Url, new[] { _unpaid });
        await cut.Row("Dan").Button("Create").ClickAsync();

        var sent = Api.Sent<MembershipFee>("POST /membership-fees");
        Assert.Equal((_none.MemberId, Year, 500m, new DateOnly(Year, 3, 31), FeeStatus.Unpaid),
            (sent.MemberId, sent.Year, sent.Amount, sent.DueDate, sent.Status));
        Assert.Equal(["Bo X"], cut.Column(0));
    }

    [Fact]
    public async Task MarkPaid_KeepsTheFeeAndSetsTodaysDate()
    {
        var cut = RenderPage(_unpaid);

        await cut.Row("Bo").Button("Mark paid").ClickAsync();

        var sent = Api.Sent<MembershipFee>($"PUT /membership-fees/{_unpaid.FeeId}");
        Assert.Equal((_unpaid.FeeId, _unpaid.MemberId, Year, 600m, _unpaid.DueDate),
            (sent.Id, sent.MemberId, sent.Year, sent.Amount, sent.DueDate));
        Assert.Equal((FeeStatus.Paid, DateOnly.FromDateTime(DateTime.Today)), (sent.Status, sent.PaidDate));
        Assert.Equal(2, Api.Count($"GET {Url}"));
    }

    [Fact]
    public async Task Delete_AsksFirst()
    {
        var cut = RenderPage(_paid);
        await cut.Row("Anna").Button("Delete").ClickAsync();
        Assert.Contains("Delete fee for Anna X?", cut.Dialog().Text(), StringComparison.Ordinal);

        await cut.Dialog().Button("Delete").ClickAsync();

        Assert.Equal(1, Api.Count($"DELETE /membership-fees/{_paid.FeeId}"));
        Assert.Equal(2, Api.Count($"GET {Url}"));
    }

    [Fact]
    public async Task RejectedChanges_ShowWhyWithoutReloading()
    {
        Api.Fails("POST /membership-fees", "Fee exists.");
        Api.Fails($"PUT /membership-fees/{_unpaid.FeeId}", "Fee is locked.");
        var cut = RenderPage(_none, _unpaid);

        await cut.Row("Dan").Button("Create").ClickAsync();
        Assert.Contains("Fee exists.", cut.Alert(), StringComparison.Ordinal);

        await cut.Row("Bo").Button("Mark paid").ClickAsync();
        Assert.Contains("Fee is locked.", cut.Alert(), StringComparison.Ordinal);
        Assert.Equal(1, Api.Count($"GET {Url}"));
    }

    [Fact]
    public async Task BulkCreate_WithoutAnAgeLimitCoversEveryoneMissingAFee()
    {
        var cut = RenderPage(_none, _paid);
        await cut.Button("Create fees for all").ClickAsync();
        await cut.Field("Amount (SEK)").SetAsync("650");
        await cut.Field("Due date").SetAsync($"{Year}-05-31");

        await cut.Button("Create 1 fee").ClickAsync();

        var sent = Api.Sent<BulkFeeRequest>("POST /membership-fees/bulk");
        Assert.Equal((Year, 650m, new DateOnly(Year, 5, 31)), (sent.Year, sent.Amount, sent.DueDate));
        Assert.Equal((null, null), (sent.MinAge, sent.AgeOp));
        Assert.Empty(cut.FindAll("#ageFilterToggle"));
        Assert.Equal(2, Api.Count($"GET {Url}"));
    }

    [Fact]
    public async Task BulkCreate_CountsAndSendsTheAgeLimit()
    {
        var cut = RenderPage(Fee("Old", null, born: Year - 19), Fee("Exact", null, born: Year - 18), Fee("Young", null, born: Year - 17));
        await cut.Button("Create fees for all").ClickAsync();
        Assert.NotNull(cut.Button("Create 3 fees"));

        await cut.Find("#ageFilterToggle").SetAsync(true);
        Assert.NotNull(cut.Button("Create 2 fees"));
        Assert.Contains($"born in or before {Year - 18}", cut.Markup, StringComparison.Ordinal);

        await cut.Field("Operator").SetAsync(">");
        Assert.Contains($"born before {Year - 18}", cut.Markup, StringComparison.Ordinal);
        await cut.Button("Create 1 fee").ClickAsync();

        var sent = Api.Sent<BulkFeeRequest>("POST /membership-fees/bulk");
        Assert.Equal((18, ">"), (sent.MinAge, sent.AgeOp));
    }

    [Fact]
    public async Task BulkCreate_IsOffWhenNobodyIsOldEnough()
    {
        var cut = RenderPage(_none);
        await cut.Button("Create fees for all").ClickAsync();
        await cut.Find("#ageFilterToggle").SetAsync(true);

        await cut.Field("Age (years)").SetAsync("120");

        Assert.True(cut.Button("Create 0 fees").HasAttribute("disabled"));

        await cut.Button("Cancel").ClickAsync();
        Assert.Empty(cut.FindAll("#ageFilterToggle"));
    }

    [Fact]
    public async Task RejectedBulkCreate_ShowsWhyAndKeepsTheForm()
    {
        Api.Fails("POST /membership-fees/bulk", "Amount must be positive.");
        var cut = RenderPage(_none);
        await cut.Button("Create fees for all").ClickAsync();

        await cut.Button("Create 1 fee").ClickAsync();

        Assert.Contains("Amount must be positive.", cut.Alert(), StringComparison.Ordinal);
        Assert.False(cut.Button("Create 1 fee").HasAttribute("disabled"));
    }
}
