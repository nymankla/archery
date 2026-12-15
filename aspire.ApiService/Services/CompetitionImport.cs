using Archery.Data;
using Archery.Data.Models;
using aspire.ApiService.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace aspire.ApiService.Services;

/// <summary>One run of a competition import. A row updates the competition with the same name and date.</summary>
internal sealed class CompetitionImport : SpreadsheetImport
{
    private readonly ArcheryDbContext _db;

    // Nothing makes name + date unique, so a key can match several competitions. Added ones join the lookup, so a row
    // repeated in the file updates.
    private readonly Dictionary<(string Name, DateOnly Date), List<Competition>> _byKey;

    private CompetitionImport(ArcheryDbContext db, List<Competition> existing)
    {
        _db = db;
        _byKey = existing.GroupBy(c => (c.Name, c.Date)).ToDictionary(g => g.Key, g => g.ToList());
    }

    public static async Task<CompetitionImport> StartAsync(ArcheryDbContext db, CancellationToken ct)
        => new(db, await db.Competitions.ToListAsync(ct));

    protected override RowOutcome Import(Dictionary<string, string> row)
    {
        var parsed = CompetitionImportRow.Parse(row);
        if (parsed is not Success<CompetitionImportRow>(var input))
        {
            return new RowRejected(parsed.Errors);
        }

        var matches = _byKey.GetValueOrDefault((input.Name, input.Date)) ?? [];
        if (matches.Count > 1)
        {
            return new RowRejected([$"matches {matches.Count} existing competitions."]);
        }

        if (matches.SingleOrDefault() is not { } existing)
        {
            return AddNew(input);
        }

        input.ApplyTo(existing);
        return new RowUpdated();
    }

    private RowAdded AddNew(CompetitionImportRow input)
    {
        var competition = new Competition { Id = Guid.NewGuid() };
        input.ApplyTo(competition);
        _db.Competitions.Add(competition);
        _byKey[(input.Name, input.Date)] = [competition];
        return new RowAdded();
    }
}
