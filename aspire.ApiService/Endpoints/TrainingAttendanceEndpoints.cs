using aspire.ApiService.Infrastructure;
using aspire.ApiService.Services;

namespace aspire.ApiService.Endpoints;

public static class TrainingAttendanceEndpoints
{
    public static IEndpointRouteBuilder MapTrainingAttendanceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/training-attendance").WithTags("TrainingAttendance").RequireAuthorization();

        group.MapGet("/dates", GetDates);
        group.MapGet("/by-date", GetByDate);
        group.MapPut("/by-date", SaveAttendance);
        group.MapGet("/by-date/export", ExportAttendance);

        return app;
    }

    private static async Task<IResult> GetDates(ITrainingAttendanceService svc, CancellationToken ct)
        => Results.Ok(await svc.GetTrainingDatesAsync(ct));

    private static async Task<IResult> GetByDate(DateOnly date, ITrainingAttendanceService svc, CancellationToken ct)
        => await svc.GetByDateAsync(date, ct) is { } detail
            ? Results.Ok(detail)
            : Results.Ok(new { sessionId = (Guid?)null, date, notes = (string?)null, attendees = new List<object>() });

    private static async Task<IResult> SaveAttendance(DateOnly date, SaveAttendanceRequest request, ITrainingAttendanceService svc, CancellationToken ct)
        => (await svc.SaveAttendanceAsync(date, request, ct)).ToHttpResult(detail => Results.Ok(detail));

    private static async Task<IResult> ExportAttendance(DateOnly date, string format, ITrainingAttendanceService svc, CancellationToken ct)
    {
        var file = await svc.ExportAsync(date, ExportFormats.Parse(format), ct);
        return file is null
            ? Results.NotFound()
            : Results.File(file.Content, file.ContentType, file.FileName);
    }
}
