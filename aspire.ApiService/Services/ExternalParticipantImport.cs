using Archery.Data;
using Archery.Data.Models;
using aspire.ApiService.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace aspire.ApiService.Services;

/// <summary>One run of a guest import. A row updates the guest with the same email; one without email is always new.</summary>
sealed class ExternalParticipantImport : SpreadsheetImport
{
    readonly ArcheryDbContext _db;

    // Nothing makes email unique, so one can match several guests. Added ones join the lookup, so a row repeated in
    // the file updates.
    readonly Dictionary<string, List<ExternalParticipant>> _byEmail;

    ExternalParticipantImport(ArcheryDbContext db, List<ExternalParticipant> withEmail)
    {
        _db = db;
        _byEmail = withEmail.GroupBy(p => p.Email!).ToDictionary(g => g.Key, g => g.ToList());
    }

    public static async Task<ExternalParticipantImport> StartAsync(ArcheryDbContext db, CancellationToken ct)
        => new(db, await db.ExternalParticipants.Where(p => p.Email != null).ToListAsync(ct));

    protected override IReadOnlyList<string> TryAdd(Dictionary<string, string> row)
    {
        var parsed = ExternalParticipantImportRow.Parse(row);
        if (parsed is not Success<ExternalParticipantImportRow>(var input))
            return parsed.Errors;

        var matches = FindMatches(input.Email);
        if (matches.Count > 1)
            return [$"matches {matches.Count} existing guests."];

        if (matches.SingleOrDefault() is { } existing)
        {
            input.ApplyTo(existing);
            Updated++;
        }
        else
        {
            AddNew(input);
        }
        return [];
    }

    List<ExternalParticipant> FindMatches(string? email)
        => email is null ? [] : _byEmail.GetValueOrDefault(email) ?? [];

    void AddNew(ExternalParticipantImportRow input)
    {
        var guest = new ExternalParticipant { Id = Guid.NewGuid() };
        input.ApplyTo(guest);
        _db.ExternalParticipants.Add(guest);
        if (input.Email is not null)
            _byEmail[input.Email] = [guest];
        Imported++;
    }
}
