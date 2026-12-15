using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using aspire.ApiService.Services;
using Wire = Archery.Client;

namespace UnitTests;

/// <summary>What each route adds on top of its service: binding, status codes and the error shape.</summary>
public class ApiEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient client = factory.CreateSignedInClient();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Wire.Member NewMember(string? personnummer = null) => new()
    {
        FirstName = "Anna",
        LastName = "Berg",
        Email = $"{Guid.NewGuid()}@example.se",
        Personnummer = personnummer,
        DateOfBirth = new DateOnly(1990, 1, 1),
        JoinDate = new DateOnly(2020, 1, 1),
        IsActive = true
    };

    private static Wire.Competition NewCompetition() => new()
    {
        Name = $"Open {Guid.NewGuid()}",
        Date = new DateOnly(2025, 6, 1),
        Location = "Lund",
        RoundType = "WA720",
        Type = CompetitionType.Field
    };

    private async Task<T> CreateAsync<T>(string route, T body)
    {
        var response = await client.PostAsJsonAsync(route, body, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, string expected)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var errors = body.RootElement.GetProperty("errors").EnumerateArray().Select(e => e.GetString());
        Assert.Contains(expected, errors);
    }

    private Task<HttpResponseMessage> ImportAsync(string route, string content, string fileName = "upload.csv")
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(file, "file", fileName);
        return client.PostAsync(route, form, Ct);
    }

    [Fact]
    public async Task Members_SupportTheFullLifecycle()
    {
        var created = await CreateAsync("/members", NewMember());
        var route = $"/members/{created.Id}";

        var fetched = await client.GetFromJsonAsync<Wire.Member>(route, Ct);
        Assert.Equal(created.Email, fetched?.Email);

        var all = await client.GetFromJsonAsync<List<Wire.Member>>("/members", Ct);
        Assert.Contains(all!, m => m.Id == created.Id);

        created.FirstName = "Ny";
        var updated = await client.PutAsJsonAsync(route, created, Ct);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal("Ny", (await updated.Content.ReadFromJsonAsync<Wire.Member>(Ct))?.FirstName);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(route, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(route, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(route, Ct)).StatusCode);
    }

    [Fact]
    public async Task Members_CreateReturnsTheLocation()
    {
        var response = await client.PostAsJsonAsync("/members", NewMember(), Ct);

        var created = await response.Content.ReadFromJsonAsync<Wire.Member>(Ct);
        Assert.Equal($"/members/{created!.Id}", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Members_InvalidPersonnummerIsA400WithTheErrorShape()
    {
        var response = await client.PostAsJsonAsync("/members", NewMember("not-a-number"), Ct);

        await AssertErrorAsync(response, "Personnummer is invalid.");
    }

    [Fact]
    public async Task Members_UpdatingAMissingMemberIs404()
    {
        var response = await client.PutAsJsonAsync($"/members/{Guid.NewGuid()}", NewMember(), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("csv", "text/csv", "members.csv")]
    [InlineData("xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "members.xlsx")]
    public async Task Members_ExportReturnsADownload(string format, string contentType, string fileName)
    {
        var response = await client.GetAsync($"/members/export?format={format}", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(contentType, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(fileName, response.Content.Headers.ContentDisposition?.FileName);
    }

    [Fact]
    public async Task Fees_SupportTheFullLifecycle()
    {
        var memberId = Guid.NewGuid();
        var created = await CreateAsync("/membership-fees", new Wire.MembershipFee
        {
            MemberId = memberId,
            Year = 2025,
            Amount = 500,
            DueDate = new DateOnly(2025, 3, 31),
            Status = FeeStatus.Unpaid
        });
        var route = $"/membership-fees/{created.Id}";

        Assert.Equal(500, (await client.GetFromJsonAsync<Wire.MembershipFee>(route, Ct))?.Amount);
        Assert.Single((await client.GetFromJsonAsync<List<Wire.MembershipFee>>($"/membership-fees?memberId={memberId}", Ct))!);
        Assert.Single((await client.GetFromJsonAsync<List<Wire.MembershipFee>>($"/membership-fees/member/{memberId}", Ct))!);

        created.Status = FeeStatus.Paid;
        var updated = await client.PutAsJsonAsync(route, created, Ct);
        Assert.Equal(FeeStatus.Paid, (await updated.Content.ReadFromJsonAsync<Wire.MembershipFee>(Ct))?.Status);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(route, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(route, Ct)).StatusCode);
    }

    [Fact]
    public async Task Fees_ADuplicateIsA400()
    {
        var fee = new Wire.MembershipFee { MemberId = Guid.NewGuid(), Year = 2025, DueDate = new DateOnly(2025, 3, 31) };
        await CreateAsync("/membership-fees", fee);

        var response = await client.PostAsJsonAsync("/membership-fees", fee, Ct);

        await AssertErrorAsync(response, "A membership fee already exists for this member and year.");
    }

    [Fact]
    public async Task Fees_BulkCreateReportsHowManyWereCreated()
    {
        var response = await client.PostAsJsonAsync("/membership-fees/bulk", new Wire.BulkFeeRequest
        {
            Year = 1900,
            Amount = 500,
            DueDate = new DateOnly(1900, 3, 31),
            MinAge = 200
        }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(0, body.RootElement.GetProperty("created").GetInt32());
    }

    [Fact]
    public async Task Fees_OverviewListsActiveMembersForTheYear()
    {
        var member = await CreateAsync("/members", NewMember());

        var response = await client.GetAsync("/membership-fees/overview?year=2025", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(member.Id.ToString(), await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fees_OverviewDefaultsToThisYear() => Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/membership-fees/overview", Ct)).StatusCode);

    [Fact]
    public async Task Competitions_SupportTheFullLifecycle()
    {
        var created = await CreateAsync("/competitions", NewCompetition());
        var route = $"/competitions/{created.Id}";

        Assert.Equal(CompetitionType.Field, (await client.GetFromJsonAsync<Wire.Competition>(route, Ct))?.Type);
        Assert.Contains((await client.GetFromJsonAsync<List<Wire.Competition>>("/competitions", Ct))!, c => c.Id == created.Id);

        created.Location = "Malmö";
        var updated = await client.PutAsJsonAsync(route, created, Ct);
        Assert.Equal("Malmö", (await updated.Content.ReadFromJsonAsync<Wire.Competition>(Ct))?.Location);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(route, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(route, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(route, created, Ct)).StatusCode);
    }

    [Fact]
    public async Task Guests_SupportTheFullLifecycle()
    {
        var created = await CreateAsync("/external-participants", new Wire.ExternalParticipant { FirstName = "Bo", LastName = "Dahl" });
        var route = $"/external-participants/{created.Id}";

        Assert.Equal("Bo", (await client.GetFromJsonAsync<Wire.ExternalParticipant>(route, Ct))?.FirstName);
        Assert.Contains((await client.GetFromJsonAsync<List<Wire.ExternalParticipant>>("/external-participants", Ct))!, p => p.Id == created.Id);

        created.FirstName = "Bosse";
        var updated = await client.PutAsJsonAsync(route, created, Ct);
        Assert.Equal("Bosse", (await updated.Content.ReadFromJsonAsync<Wire.ExternalParticipant>(Ct))?.FirstName);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(route, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(route, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(route, created, Ct)).StatusCode);
    }

    [Fact]
    public async Task Results_SupportTheFullLifecycle()
    {
        var competitionId = Guid.NewGuid();
        var created = await CreateAsync("/competition-results", new Wire.CompetitionResult
        {
            CompetitionId = competitionId,
            MemberId = Guid.NewGuid(),
            TotalScore = 600
        });
        var route = $"/competition-results/{created.Id}";

        Assert.Equal(600, (await client.GetFromJsonAsync<Wire.CompetitionResult>(route, Ct))?.TotalScore);
        Assert.Single((await client.GetFromJsonAsync<List<Wire.CompetitionResult>>($"/competition-results/competition/{competitionId}", Ct))!);

        created.TotalScore = 650;
        var updated = await client.PutAsJsonAsync(route, created, Ct);
        Assert.Equal(650, (await updated.Content.ReadFromJsonAsync<Wire.CompetitionResult>(Ct))?.TotalScore);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(route, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(route, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(route, created, Ct)).StatusCode);
    }

    [Fact]
    public async Task Results_WithoutAParticipantIsA400()
    {
        var response = await client.PostAsJsonAsync("/competition-results", new Wire.CompetitionResult { CompetitionId = Guid.NewGuid() }, Ct);

        await AssertErrorAsync(response, "Exactly one of MemberId or ExternalParticipantId must be provided.");
    }

    [Fact]
    public async Task Registrations_SupportTheFullLifecycle()
    {
        var competitionId = Guid.NewGuid();
        var created = await CreateAsync("/competition-participants", new Wire.CompetitionParticipant
        {
            CompetitionId = competitionId,
            ExternalParticipantId = Guid.NewGuid()
        });
        var route = $"/competition-participants/{created.Id}";

        Assert.Single((await client.GetFromJsonAsync<List<Wire.CompetitionParticipant>>($"/competition-participants/competition/{competitionId}", Ct))!);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(route, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(route, Ct)).StatusCode);
    }

    [Fact]
    public async Task Registrations_WithoutAParticipantIsA400()
    {
        var response = await client.PostAsJsonAsync("/competition-participants", new Wire.CompetitionParticipant { CompetitionId = Guid.NewGuid() }, Ct);

        await AssertErrorAsync(response, "Exactly one of MemberId or ExternalParticipantId must be provided.");
    }

    [Fact]
    public async Task Training_SavedAttendanceCanBeReadAndExported()
    {
        const string date = "2025-06-01";

        var saved = await client.PutAsJsonAsync($"/training-attendance/by-date?date={date}", new SaveAttendanceRequest("Rain", [], []), Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var detail = await client.GetFromJsonAsync<TrainingSessionDetail>($"/training-attendance/by-date?date={date}", Ct);
        Assert.Equal("Rain", detail?.Notes);
        Assert.Contains(new DateOnly(2025, 6, 1), (await client.GetFromJsonAsync<List<DateOnly>>("/training-attendance/dates", Ct))!);

        var export = await client.GetAsync($"/training-attendance/by-date/export?date={date}&format=csv", Ct);
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.Equal("training-attendance-2025-06-01.csv", export.Content.Headers.ContentDisposition?.FileName);
    }

    [Fact]
    public async Task Training_ADateWithoutASessionReadsAsEmpty()
    {
        var response = await client.GetAsync("/training-attendance/by-date?date=1999-01-01", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("sessionId").ValueKind);
        Assert.Equal("1999-01-01", body.RootElement.GetProperty("date").GetString());
        Assert.Empty(body.RootElement.GetProperty("attendees").EnumerateArray());
    }

    [Fact]
    public async Task Training_ExportingADateWithoutASessionIs404()
    {
        var response = await client.GetAsync("/training-attendance/by-date/export?date=1999-01-01&format=csv", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Dashboard_Responds() => Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/dashboard", Ct)).StatusCode);

    [Theory]
    [InlineData("/members/import", "FirstName,LastName,DateOfBirth\nImport,Test,1990-01-01\n")]
    [InlineData("/competitions/import", "Name,Date,Location,RoundType\nImport Test,2025-06-01,Lund,WA720\n")]
    [InlineData("/external-participants/import", "FirstName,LastName\nImport,Test\n")]
    public async Task Imports_ReturnWhatHappened(string route, string csv)
    {
        var response = await ImportAsync(route, csv);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<ImportResult>(Ct);
        Assert.Equal(1, result!.Imported + result.Updated);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public async Task Imports_RowErrorsAreStillA200()
    {
        var response = await ImportAsync("/external-participants/import", "FirstName,LastName\n,Test\n");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<ImportResult>(Ct);
        Assert.Equal("Row 2: FirstName is required.", Assert.Single(result!.Errors));
    }

    [Fact]
    public async Task Imports_AnUnreadableFileIsA400ThatHidesTheParserDetails()
    {
        var response = await ImportAsync("/members/import", string.Empty);

        await AssertErrorAsync(response, "The file could not be read. Upload a CSV or .xlsx file with a header row.");
    }

    [Fact]
    public async Task Imports_AnUnreadableWorkbookIsA400()
    {
        var response = await ImportAsync("/members/import", "not a workbook", "members.xlsx");

        await AssertErrorAsync(response, "The file could not be read. Upload a CSV or .xlsx file with a header row.");
    }
}
