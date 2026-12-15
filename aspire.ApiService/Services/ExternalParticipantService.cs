using Archery.Data;
using aspire.ApiService.Infrastructure;
using Archery.Data.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace aspire.ApiService.Services;

public class ExternalParticipantService(ArcheryDbContext db) : IExternalParticipantService
{
    public async Task<IReadOnlyList<ExternalParticipant>> GetAllAsync(CancellationToken ct = default)
        => await db.ExternalParticipants.AsNoTracking()
            .OrderBy(p => p.LastName).ThenBy(p => p.FirstName)
            .ToListAsync(ct);

    public async Task<ExternalParticipant?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await db.ExternalParticipants.FindAsync([id], ct);

    public async Task<ExternalParticipant> CreateAsync(ExternalParticipant participant, CancellationToken ct = default)
    {
        participant.Id = Guid.NewGuid();
        db.ExternalParticipants.Add(participant);
        await db.SaveChangesAsync(ct);
        return participant;
    }

    public async Task<ExternalParticipant?> UpdateAsync(Guid id, ExternalParticipant input, CancellationToken ct = default)
    {
        var participant = await db.ExternalParticipants.FindAsync([id], ct);
        if (participant is null)
        {
            return null;
        }

        participant.FirstName = input.FirstName;
        participant.LastName = input.LastName;
        participant.Phone = input.Phone;
        participant.Email = input.Email;
        participant.ClubAffiliation = input.ClubAffiliation;
        await db.SaveChangesAsync(ct);
        return participant;
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var participant = await db.ExternalParticipants.FindAsync([id], ct);
        if (participant is null)
        {
            return false;
        }

        db.ExternalParticipants.Remove(participant);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<ImportResult> ImportAsync(IFormFile file, CancellationToken ct = default)
    {
        var rows = SpreadsheetParser.Parse(file);
        var import = await ExternalParticipantImport.StartAsync(db, ct);
        import.AddRows(rows);
        await db.SaveChangesAsync(ct);
        return import.Result;
    }
}
