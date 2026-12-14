using System.Text;
using Archery.Data.Models;
using aspire.ApiService.Infrastructure;
using aspire.ApiService.Services;
using Npgsql;

namespace UnitTests;

public class TrainingAttendanceExportTests
{
    static readonly DateOnly Date = new(2025, 6, 1);

    [Fact]
    public async Task ExportAsync_ReturnsNullWithoutASession()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        Assert.Null(await new TrainingAttendanceService(db).ExportAsync(Date, ExportFormat.Csv, ct));
    }

    [Fact]
    public async Task ExportAsync_SortsMembersAndGuestsTogetherByName()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var member = new Member { Id = Guid.NewGuid(), FirstName = "Anna", LastName = "Dahl", Personnummer = "199001010017" };
        var guest = new ExternalParticipant { Id = Guid.NewGuid(), FirstName = "Bo", LastName = "Berg" };
        db.Members.Add(member);
        db.ExternalParticipants.Add(guest);
        await db.SaveChangesAsync(ct);
        var svc = new TrainingAttendanceService(db);
        await svc.SaveAttendanceAsync(Date, new SaveAttendanceRequest(null, [member.Id], [guest.Id]), ct);

        var file = await svc.ExportAsync(Date, ExportFormat.Csv, ct);

        Assert.NotNull(file);
        Assert.Equal("training-attendance-2025-06-01.csv", file.FileName);
        Assert.Equal(
            "First Name,Last Name,Personnummer,Category\n" +
            "Bo,Berg,,Guest\n" +
            "Anna,Dahl,199001010017,Member\n",
            Encoding.UTF8.GetString(file.Content).ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task SaveAttendanceAsync_StoresTheNotes()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        var result = await new TrainingAttendanceService(db).SaveAttendanceAsync(Date, new SaveAttendanceRequest("Rain", [], []), ct);

        Assert.Equal("Rain", result.Value?.Notes);
    }

    [Fact]
    public async Task SaveAttendanceAsync_TurnsAConcurrentSaveIntoAValidationError()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.CreateFailing();
        db.FailWith = PostgresErrorCodes.UniqueViolation;

        var result = await new TrainingAttendanceService(db).SaveAttendanceAsync(Date, new SaveAttendanceRequest(null, [Guid.NewGuid()], []), ct);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.Contains("Attendance for this date was changed by someone else. Reload and try again.", result.Errors);
    }
}
