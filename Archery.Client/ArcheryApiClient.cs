using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization.Metadata;

namespace Archery.Client;

public class ArcheryApiClient(
    HttpClient httpClient,
    IArcheryTokenProvider tokenProvider) : IArcheryApiClient
{
    public Task<ImportResult?> ImportMembersAsync(byte[] content, string fileName, CancellationToken ct = default)
        => ImportAsync("/members/import", content, fileName, ct);

    private async Task<ImportResult?> ImportAsync(string url, byte[] content, string fileName, CancellationToken ct)
    {
        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(content);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(
            fileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)
                ? "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
                : "text/csv");
        form.Add(fileContent, "file", fileName);
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = form
        };
        await AddBearerTokenAsync(request, ct);
        using var response = await httpClient.SendAsync(request, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync(ArcheryJsonContext.Default.ImportResult, ct);
    }

    public Task<DashboardData?> GetDashboardAsync(CancellationToken ct = default)
        => GetFromJsonAsync("/dashboard", ArcheryJsonContext.Default.DashboardData, ct);

    public Task<Member[]> GetMembersAsync(CancellationToken ct = default)
        => GetListAsync("/members", ArcheryJsonContext.Default.MemberArray, ct);

    public Task<Member?> GetMemberAsync(Guid id, CancellationToken ct = default)
        => GetFromJsonAsync($"/members/{id}", ArcheryJsonContext.Default.Member, ct);

    public Task CreateMemberAsync(Member member, CancellationToken ct = default)
        => SendAsJsonAsync(HttpMethod.Post, "/members", member, ArcheryJsonContext.Default.Member, ct);

    public Task UpdateMemberAsync(Guid id, Member member, CancellationToken ct = default)
        => SendAsJsonAsync(HttpMethod.Put, $"/members/{id}", member, ArcheryJsonContext.Default.Member, ct);

    public Task DeleteMemberAsync(Guid id, CancellationToken ct = default)
        => SendAsync(HttpMethod.Delete, $"/members/{id}", ct);

    public Task<ExportedFile?> ExportMembersAsync(string format, CancellationToken ct = default)
        => GetBytesAsync($"/members/export?format={format}", ct);

    public Task<MembershipFee[]> GetFeesByMemberAsync(Guid memberId, CancellationToken ct = default)
        => GetListAsync($"/membership-fees/member/{memberId}", ArcheryJsonContext.Default.MembershipFeeArray, ct);

    public Task<MemberFeeOverview[]> GetFeeOverviewAsync(int year, CancellationToken ct = default)
        => GetListAsync($"/membership-fees/overview?year={year}", ArcheryJsonContext.Default.MemberFeeOverviewArray, ct);

    public Task BulkCreateFeesAsync(BulkFeeRequest req, CancellationToken ct = default)
        => SendAsJsonAsync(HttpMethod.Post, "/membership-fees/bulk", req, ArcheryJsonContext.Default.BulkFeeRequest, ct);

    public Task CreateFeeAsync(MembershipFee fee, CancellationToken ct = default)
        => SendAsJsonAsync(HttpMethod.Post, "/membership-fees", fee, ArcheryJsonContext.Default.MembershipFee, ct);

    public Task UpdateFeeAsync(Guid id, MembershipFee fee, CancellationToken ct = default)
        => SendAsJsonAsync(HttpMethod.Put, $"/membership-fees/{id}", fee, ArcheryJsonContext.Default.MembershipFee, ct);

    public Task DeleteFeeAsync(Guid id, CancellationToken ct = default)
        => SendAsync(HttpMethod.Delete, $"/membership-fees/{id}", ct);

    public Task<Competition[]> GetCompetitionsAsync(CancellationToken ct = default)
        => GetListAsync("/competitions", ArcheryJsonContext.Default.CompetitionArray, ct);

    public Task<Competition?> GetCompetitionAsync(Guid id, CancellationToken ct = default)
        => GetFromJsonAsync($"/competitions/{id}", ArcheryJsonContext.Default.Competition, ct);

    public Task CreateCompetitionAsync(Competition competition, CancellationToken ct = default)
        => SendAsJsonAsync(HttpMethod.Post, "/competitions", competition, ArcheryJsonContext.Default.Competition, ct);

    public Task UpdateCompetitionAsync(Guid id, Competition competition, CancellationToken ct = default)
        => SendAsJsonAsync(HttpMethod.Put, $"/competitions/{id}", competition, ArcheryJsonContext.Default.Competition, ct);

    public Task DeleteCompetitionAsync(Guid id, CancellationToken ct = default)
        => SendAsync(HttpMethod.Delete, $"/competitions/{id}", ct);

    public Task<ImportResult?> ImportCompetitionsAsync(byte[] content, string fileName, CancellationToken ct = default)
        => ImportAsync("/competitions/import", content, fileName, ct);

    public Task<ImportResult?> ImportExternalParticipantsAsync(byte[] content, string fileName, CancellationToken ct = default)
        => ImportAsync("/external-participants/import", content, fileName, ct);

    public Task<ExternalParticipant[]> GetExternalParticipantsAsync(CancellationToken ct = default)
        => GetListAsync("/external-participants", ArcheryJsonContext.Default.ExternalParticipantArray, ct);

    public Task CreateExternalParticipantAsync(ExternalParticipant p, CancellationToken ct = default)
        => SendAsJsonAsync(HttpMethod.Post, "/external-participants", p, ArcheryJsonContext.Default.ExternalParticipant, ct);

    public Task UpdateExternalParticipantAsync(Guid id, ExternalParticipant p, CancellationToken ct = default)
        => SendAsJsonAsync(HttpMethod.Put, $"/external-participants/{id}", p, ArcheryJsonContext.Default.ExternalParticipant, ct);

    public Task DeleteExternalParticipantAsync(Guid id, CancellationToken ct = default)
        => SendAsync(HttpMethod.Delete, $"/external-participants/{id}", ct);

    public Task<CompetitionParticipant[]> GetParticipantsByCompetitionAsync(Guid competitionId, CancellationToken ct = default)
        => GetListAsync($"/competition-participants/competition/{competitionId}", ArcheryJsonContext.Default.CompetitionParticipantArray, ct);

    public Task RegisterParticipantAsync(CompetitionParticipant participant, CancellationToken ct = default)
        => SendAsJsonAsync(HttpMethod.Post, "/competition-participants", participant, ArcheryJsonContext.Default.CompetitionParticipant, ct);

    public Task RemoveParticipantAsync(Guid id, CancellationToken ct = default)
        => SendAsync(HttpMethod.Delete, $"/competition-participants/{id}", ct);

    public Task<CompetitionResult[]> GetResultsByCompetitionAsync(Guid competitionId, CancellationToken ct = default)
        => GetListAsync($"/competition-results/competition/{competitionId}", ArcheryJsonContext.Default.CompetitionResultArray, ct);

    public Task CreateResultAsync(CompetitionResult result, CancellationToken ct = default)
        => SendAsJsonAsync(HttpMethod.Post, "/competition-results", result, ArcheryJsonContext.Default.CompetitionResult, ct);

    public Task UpdateResultAsync(Guid id, CompetitionResult result, CancellationToken ct = default)
        => SendAsJsonAsync(HttpMethod.Put, $"/competition-results/{id}", result, ArcheryJsonContext.Default.CompetitionResult, ct);

    public Task DeleteResultAsync(Guid id, CancellationToken ct = default)
        => SendAsync(HttpMethod.Delete, $"/competition-results/{id}", ct);

    public Task<DateOnly[]> GetTrainingDatesAsync(CancellationToken ct = default)
        => GetListAsync("/training-attendance/dates", ArcheryJsonContext.Default.DateOnlyArray, ct);

    public Task<TrainingSessionDetail?> GetTrainingAttendanceByDateAsync(DateOnly date, CancellationToken ct = default)
        => GetFromJsonAsync($"/training-attendance/by-date?date={date:yyyy-MM-dd}", ArcheryJsonContext.Default.TrainingSessionDetail, ct);

    public Task SaveTrainingAttendanceAsync(DateOnly date, SaveTrainingAttendanceRequest request, CancellationToken ct = default)
        => SendAsJsonAsync(HttpMethod.Put, $"/training-attendance/by-date?date={date:yyyy-MM-dd}", request, ArcheryJsonContext.Default.SaveTrainingAttendanceRequest, ct);

    public Task<ExportedFile?> ExportTrainingAttendanceAsync(DateOnly date, string format, CancellationToken ct = default)
        => GetBytesAsync($"/training-attendance/by-date/export?date={date:yyyy-MM-dd}&format={format}", ct);

    private async ValueTask AddBearerTokenAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var token = await tokenProvider.GetAccessTokenAsync(ct);

        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
    }

    private async Task<T?> GetFromJsonAsync<T>(string url, JsonTypeInfo<T> typeInfo, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        await AddBearerTokenAsync(request, ct);
        using var response = await httpClient.SendAsync(request, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync(typeInfo, ct);
    }

    /// <summary>A list endpoint: a <c>null</c> body reads as an empty list, so callers never need to check.</summary>
    private async Task<T[]> GetListAsync<T>(string url, JsonTypeInfo<T[]> typeInfo, CancellationToken ct)
        => await GetFromJsonAsync(url, typeInfo, ct) ?? [];

    private async Task<ExportedFile?> GetBytesAsync(string url, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        await AddBearerTokenAsync(request, ct);
        using var response = await httpClient.SendAsync(request, ct);
        await EnsureSuccessAsync(response, ct);

        var content = await response.Content.ReadAsByteArrayAsync(ct);
        var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
            ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
            ?? "export";
        return new ExportedFile(fileName, contentType, content);
    }

    private async Task SendAsync(HttpMethod method, string url, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, url);
        await AddBearerTokenAsync(request, ct);
        using var response = await httpClient.SendAsync(request, ct);
        await EnsureSuccessAsync(response, ct);
    }

    private async Task SendAsJsonAsync<T>(
        HttpMethod method, string url, T value, JsonTypeInfo<T> typeInfo, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, url)
        {
            Content = JsonContent.Create(value, typeInfo)
        };
        await AddBearerTokenAsync(request, ct);
        using var response = await httpClient.SendAsync(request, ct);
        await EnsureSuccessAsync(response, ct);
    }

    /// <summary>
    /// Every call fails the same way: a non-success status becomes an <see cref="ArcheryApiException"/>
    /// carrying the server's own messages, so callers never inspect a raw response.
    /// </summary>
    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new ArcheryApiException(await ArcheryApiErrors.ReadAsync(response, ct));
        }
    }
}
