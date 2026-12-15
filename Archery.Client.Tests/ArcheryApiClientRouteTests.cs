using System.Net;
using System.Text.Json;

namespace Archery.Client.Tests;

/// <summary>
/// The verb and URL of every call the client can make. The routes are plain strings here and in the API, so a typo
/// would otherwise only show up as a 404 in the running app.
/// </summary>
public class ArcheryApiClientRouteTests
{
    private static readonly Guid Id = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly DateOnly Date = new(2026, 3, 9);

    private static readonly Dictionary<string, Func<ArcheryApiClient, CancellationToken, Task>> Reads = new()
    {
        ["/dashboard"] = (c, ct) => c.GetDashboardAsync(ct),
        ["/members"] = (c, ct) => c.GetMembersAsync(ct),
        [$"/members/{Id}"] = (c, ct) => c.GetMemberAsync(Id, ct),
        [$"/membership-fees/member/{Id}"] = (c, ct) => c.GetFeesByMemberAsync(Id, ct),
        ["/membership-fees/overview?year=2026"] = (c, ct) => c.GetFeeOverviewAsync(2026, ct),
        ["/competitions"] = (c, ct) => c.GetCompetitionsAsync(ct),
        [$"/competitions/{Id}"] = (c, ct) => c.GetCompetitionAsync(Id, ct),
        ["/external-participants"] = (c, ct) => c.GetExternalParticipantsAsync(ct),
        [$"/competition-participants/competition/{Id}"] = (c, ct) => c.GetParticipantsByCompetitionAsync(Id, ct),
        [$"/competition-results/competition/{Id}"] = (c, ct) => c.GetResultsByCompetitionAsync(Id, ct),
        ["/training-attendance/dates"] = (c, ct) => c.GetTrainingDatesAsync(ct),
        ["/training-attendance/by-date?date=2026-03-09"] = (c, ct) => c.GetTrainingAttendanceByDateAsync(Date, ct),
        ["/members/export?format=csv"] = (c, ct) => c.ExportMembersAsync("csv", ct),
        ["/training-attendance/by-date/export?date=2026-03-09&format=xlsx"] =
            (c, ct) => c.ExportTrainingAttendanceAsync(Date, "xlsx", ct)
    };

    private static readonly Dictionary<string, Func<ArcheryApiClient, CancellationToken, Task>> Writes = new()
    {
        ["POST /members"] = (c, ct) => c.CreateMemberAsync(new Member(), ct),
        [$"PUT /members/{Id}"] = (c, ct) => c.UpdateMemberAsync(Id, new Member(), ct),
        [$"DELETE /members/{Id}"] = (c, ct) => c.DeleteMemberAsync(Id, ct),
        ["POST /membership-fees"] = (c, ct) => c.CreateFeeAsync(new MembershipFee(), ct),
        ["POST /membership-fees/bulk"] = (c, ct) => c.BulkCreateFeesAsync(new BulkFeeRequest(), ct),
        [$"PUT /membership-fees/{Id}"] = (c, ct) => c.UpdateFeeAsync(Id, new MembershipFee(), ct),
        [$"DELETE /membership-fees/{Id}"] = (c, ct) => c.DeleteFeeAsync(Id, ct),
        ["POST /competitions"] = (c, ct) => c.CreateCompetitionAsync(new Competition(), ct),
        [$"PUT /competitions/{Id}"] = (c, ct) => c.UpdateCompetitionAsync(Id, new Competition(), ct),
        [$"DELETE /competitions/{Id}"] = (c, ct) => c.DeleteCompetitionAsync(Id, ct),
        ["POST /external-participants"] = (c, ct) => c.CreateExternalParticipantAsync(new ExternalParticipant(), ct),
        [$"PUT /external-participants/{Id}"] = (c, ct) => c.UpdateExternalParticipantAsync(Id, new ExternalParticipant(), ct),
        [$"DELETE /external-participants/{Id}"] = (c, ct) => c.DeleteExternalParticipantAsync(Id, ct),
        ["POST /competition-participants"] = (c, ct) => c.RegisterParticipantAsync(new CompetitionParticipant(), ct),
        [$"DELETE /competition-participants/{Id}"] = (c, ct) => c.RemoveParticipantAsync(Id, ct),
        ["POST /competition-results"] = (c, ct) => c.CreateResultAsync(new CompetitionResult(), ct),
        [$"PUT /competition-results/{Id}"] = (c, ct) => c.UpdateResultAsync(Id, new CompetitionResult(), ct),
        [$"DELETE /competition-results/{Id}"] = (c, ct) => c.DeleteResultAsync(Id, ct),
        ["PUT /training-attendance/by-date?date=2026-03-09"] =
            (c, ct) => c.SaveTrainingAttendanceAsync(Date, new SaveTrainingAttendanceRequest(), ct)
    };

    private static readonly Dictionary<string, Func<ArcheryApiClient, byte[], string, CancellationToken, Task<ImportResult?>>> Imports = new()
    {
        ["/members/import"] = (c, content, name, ct) => c.ImportMembersAsync(content, name, ct),
        ["/competitions/import"] = (c, content, name, ct) => c.ImportCompetitionsAsync(content, name, ct),
        ["/external-participants/import"] = (c, content, name, ct) => c.ImportExternalParticipantsAsync(content, name, ct)
    };

    public static TheoryData<string> ReadUrls => [.. Reads.Keys];

    public static TheoryData<string> WriteRequests => [.. Writes.Keys];

    public static TheoryData<string> ImportUrls => [.. Imports.Keys];

    private static ArcheryApiClient ClientFor(StubHttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://apiservice") }, new StubTokenProvider("tok"));

    [Theory]
    [MemberData(nameof(ReadUrls))]
    public async Task Read_GetsTheRoute(string url)
    {
        var handler = StubHttpMessageHandler.Json("null");

        await Reads[url](ClientFor(handler), TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Get, handler.LastRequest.Method);
        Assert.Equal(url, handler.LastRequest.RequestUri!.PathAndQuery);
    }

    [Theory]
    [MemberData(nameof(WriteRequests))]
    public async Task Write_UsesTheVerbAndRoute(string request)
    {
        var handler = StubHttpMessageHandler.Status(HttpStatusCode.NoContent);

        await Writes[request](ClientFor(handler), TestContext.Current.CancellationToken);

        Assert.Equal(request, $"{handler.LastRequest.Method} {handler.LastRequest.RequestUri!.PathAndQuery}");
    }

    [Theory]
    [MemberData(nameof(ImportUrls))]
    public async Task Import_UploadsTheFileAndReadsTheResult(string url)
    {
        var handler = StubHttpMessageHandler.Json("""{"imported":2,"updated":1,"errors":["Row 3: Name is required."]}""");

        var result = await Imports[url](ClientFor(handler), "a,b"u8.ToArray(), "rows.csv", TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Post, handler.LastRequest.Method);
        Assert.Equal(url, handler.LastRequest.RequestUri!.PathAndQuery);
        Assert.Contains("a,b", handler.LastBody, StringComparison.Ordinal);
        Assert.NotNull(result);
        Assert.Equal((2, 1), (result.Imported, result.Updated));
        Assert.Equal(["Row 3: Name is required."], result.Errors);
    }

    [Theory]
    [InlineData("rows.csv", "text/csv")]
    [InlineData("rows.XLSX", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public async Task Import_SendsTheContentTypeOfTheFile(string fileName, string contentType)
    {
        var handler = StubHttpMessageHandler.Json("{}");

        await ClientFor(handler).ImportMembersAsync([1], fileName, TestContext.Current.CancellationToken);

        Assert.Contains($"Content-Type: {contentType}", handler.LastBody, StringComparison.Ordinal);
        Assert.Contains(fileName, handler.LastBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_WithoutHeadersGetsAUsableNameAndType()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent([1, 2, 3])
        });

        var file = await ClientFor(handler).ExportMembersAsync("csv", TestContext.Current.CancellationToken);

        Assert.NotNull(file);
        Assert.Equal("export", file.FileName);
        Assert.Equal("application/octet-stream", file.ContentType);
        Assert.Equal([1, 2, 3], file.Content);
    }

    [Fact]
    public async Task BulkCreateFees_SendsTheAgeLimit()
    {
        var handler = StubHttpMessageHandler.Status(HttpStatusCode.NoContent);

        await ClientFor(handler).BulkCreateFeesAsync(new BulkFeeRequest
        {
            Year = 2026,
            Amount = 450.50m,
            DueDate = new DateOnly(2026, 4, 30),
            MinAge = 18,
            AgeOp = ">="
        }, TestContext.Current.CancellationToken);

        using var doc = JsonDocument.Parse(handler.LastBody);
        var root = doc.RootElement;
        Assert.Equal(2026, root.GetProperty("year").GetInt32());
        Assert.Equal(450.50m, root.GetProperty("amount").GetDecimal());
        Assert.Equal("2026-04-30", root.GetProperty("dueDate").GetString());
        Assert.Equal(18, root.GetProperty("minAge").GetInt32());
        Assert.Equal(">=", root.GetProperty("ageOp").GetString());
    }
}
