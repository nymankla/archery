using Archery.Client;
using Archery.Data;
using aspire.ApiService.Infrastructure;
using Archery.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace aspire.ApiService.Services;

public class TrainingAttendanceService(ArcheryDbContext db) : ITrainingAttendanceService
{
    // Raised when another request saved the same date at the same time (the unique index on
    // TrainingSession.Date or on an attendance row fired). Reloading shows the winning save.
    private const string ConcurrentSaveError = "Attendance for this date was changed by someone else. Reload and try again.";


    public async Task<IReadOnlyList<DateOnly>> GetTrainingDatesAsync(CancellationToken ct = default)
        => await db.TrainingSessions
            .AsNoTracking()
            .OrderByDescending(s => s.Date)
            .Select(s => s.Date)
            .ToListAsync(ct);

    public async Task<TrainingSessionDetail?> GetByDateAsync(DateOnly date, CancellationToken ct = default)
    {
        var session = await db.TrainingSessions
            .AsNoTracking()
            .Include(s => s.Attendances)
                .ThenInclude(a => a.Member)
            .Include(s => s.Attendances)
                .ThenInclude(a => a.ExternalParticipant)
            .FirstOrDefaultAsync(s => s.Date == date, ct);

        if (session is null)
        {
            return null;
        }

        var attendees = session.Attendances.Select(a => new AttendeeInfo(
            a.Id,
            a.MemberId,
            a.Member?.FirstName,
            a.Member?.LastName,
            a.Member?.Personnummer,
            a.ExternalParticipantId,
            a.ExternalParticipant?.FirstName,
            a.ExternalParticipant?.LastName
        )).ToList();

        return new TrainingSessionDetail(session.Id, session.Date, session.Notes, attendees);
    }

    public async Task<Result<TrainingSessionDetail>> SaveAttendanceAsync(
        DateOnly date,
        SaveAttendanceRequest request,
        CancellationToken ct = default)
    {
        var session = await FindOrAddSessionAsync(date, ct);
        session.Notes = request.Notes;
        ApplyAttendees(session, request);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueConstraintViolation())
        {
            return new Invalid(ConcurrentSaveError);
        }

        var detail = await GetByDateAsync(date, ct)
            ?? new TrainingSessionDetail(session.Id, session.Date, session.Notes, []);
        return new Success<TrainingSessionDetail>(detail);
    }

    private async Task<TrainingSession> FindOrAddSessionAsync(DateOnly date, CancellationToken ct)
    {
        var session = await db.TrainingSessions
            .Include(s => s.Attendances)
            .FirstOrDefaultAsync(s => s.Date == date, ct);
        if (session is not null)
        {
            return session;
        }

        session = new TrainingSession { Id = Guid.NewGuid(), Date = date };
        db.TrainingSessions.Add(session);
        return session;
    }

    // Applies the difference rather than delete-all-then-insert, so the whole save is one SaveChanges (atomic)
    // and an attendee who stays never has their row deleted and re-added.
    private void ApplyAttendees(TrainingSession session, SaveAttendanceRequest request)
    {
        var memberIds = request.MemberIds.ToHashSet();
        var externalIds = request.ExternalParticipantIds.ToHashSet();

        foreach (var attendance in session.Attendances.ToList())
        {
            var stays = attendance.ToParticipant() switch
            {
                MemberParticipant(var id) => memberIds.Remove(id),
                GuestParticipant(var id) => externalIds.Remove(id)
            };
            if (!stays)
            {
                db.TrainingAttendances.Remove(attendance);
            }
        }

        // Whatever is left in the two sets was not there before.
        db.TrainingAttendances.AddRange(memberIds.Select(id => NewAttendance(session, new MemberParticipant(id))));
        db.TrainingAttendances.AddRange(externalIds.Select(id => NewAttendance(session, new GuestParticipant(id))));
    }

    private static TrainingAttendance NewAttendance(TrainingSession session, Participant who) => new()
    {
        Id = Guid.NewGuid(),
        TrainingSessionId = session.Id,
        MemberId = who.MemberId,
        ExternalParticipantId = who.ExternalParticipantId
    };

    public async Task<ExportFile?> ExportAsync(DateOnly date, ExportFormat format, CancellationToken ct = default)
    {
        var detail = await GetByDateAsync(date, ct);
        if (detail is null)
        {
            return null;
        }

        string[] headers = ["First Name", "Last Name", "Personnummer", "Category"];
        var rows = detail.Attendees
            .OrderBy(a => a.MemberLastName ?? a.ExternalParticipantLastName)
            .ThenBy(a => a.MemberFirstName ?? a.ExternalParticipantFirstName)
            .Select(a => a.ToParticipant() is MemberParticipant
                ? (IReadOnlyList<string?>)[a.MemberFirstName, a.MemberLastName, a.MemberPersonnummer, "Member"]
                : [a.ExternalParticipantFirstName, a.ExternalParticipantLastName, null, "Guest"]);

        return SpreadsheetWriter.Write(format, $"training-attendance-{date:yyyy-MM-dd}", new ExportTable("Attendance", headers, rows));
    }
}
