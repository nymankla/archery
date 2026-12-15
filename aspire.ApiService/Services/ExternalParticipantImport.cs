using Archery.Data;
using Archery.Data.Models;
using aspire.ApiService.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace aspire.ApiService.Services;

/// <summary>One run of a guest import. A row updates the guest with the same email; one without email is always new.</summary>
internal sealed class ExternalParticipantImport : SpreadsheetImport
{
    private readonly ArcheryDbContext _db;

    // Nothing makes email unique, so one can match several guests. Added ones join the lookup, so a row repeated in
    // the file updates.
    private readonly Dictionary<string, List<ExternalParticipant>> _byEmail;

    private ExternalParticipantImport(ArcheryDbContext db, List<ExternalParticipant> withEmail)
    {
        _db = db;
        _byEmail = withEmail.GroupBy(p => p.Email!).ToDictionary(g => g.Key, g => g.ToList());
    }

    public static async Task<ExternalParticipantImport> StartAsync(ArcheryDbContext db, CancellationToken ct)
        => new(db, await db.ExternalParticipants.Where(p => p.Email != null).ToListAsync(ct));

    protected override RowOutcome Import(Dictionary<string, string> row)
    {
        var parsed = ExternalParticipantImportRow.Parse(row);
        if (parsed is not Success<ExternalParticipantImportRow>(var input))
        {
            return new RowRejected(parsed.Errors);
        }

        var matches = FindMatches(input.Email);
        if (matches.Count > 1)
        {
            return new RowRejected([$"matches {matches.Count} existing guests."]);
        }

        if (matches.SingleOrDefault() is not { } existing)
        {
            return AddNew(input);
        }

        input.ApplyTo(existing);
        return new RowUpdated();
    }

    private List<ExternalParticipant> FindMatches(string? email)
        => email is null ? [] : _byEmail.GetValueOrDefault(email) ?? [];

    private RowAdded AddNew(ExternalParticipantImportRow input)
    {
        var guest = new ExternalParticipant { Id = Guid.NewGuid() };
        input.ApplyTo(guest);
        _db.ExternalParticipants.Add(guest);
        if (input.Email is not null)
        {
            _byEmail[input.Email] = [guest];
        }

        return new RowAdded();
    }
}
