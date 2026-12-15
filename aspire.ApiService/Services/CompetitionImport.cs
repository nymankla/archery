using Archery.Data;
using Archery.Data.Models;
using aspire.ApiService.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace aspire.ApiService.Services;

/// <summary>One run of a competition import. A row updates the competition with the same name and date.</summary>
sealed class CompetitionImport : SpreadsheetImport
{
    readonly ArcheryDbContext _db;

    // Nothing makes name + date unique, so a key can match several competitions. Added ones join the lookup, so a row
    // repeated in the file updates.
    readonly Dictionary<(string Name, DateOnly Date), List<Competition>> _byKey;

    CompetitionImport(ArcheryDbContext db, List<Competition> existing)
    {
        _db = db;
        _byKey = existing.GroupBy(c => (c.Name, c.Date)).ToDictionary(g => g.Key, g => g.ToList());
    }

    public static async Task<CompetitionImport> StartAsync(ArcheryDbContext db, CancellationToken ct)
        => new(db, await db.Competitions.ToListAsync(ct));

    protected override IReadOnlyList<string> TryAdd(Dictionary<string, string> row)
    {
        var parsed = CompetitionImportRow.Parse(row);
        if (parsed is not Success<CompetitionImportRow>(var input))
            return parsed.Errors;

        var matches = _byKey.GetValueOrDefault((input.Name, input.Date)) ?? [];
        if (matches.Count > 1)
            return [$"matches {matches.Count} existing competitions."];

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

    void AddNew(CompetitionImportRow input)
    {
        var competition = new Competition { Id = Guid.NewGuid() };
        input.ApplyTo(competition);
        _db.Competitions.Add(competition);
        _byKey[(input.Name, input.Date)] = [competition];
        Imported++;
    }
}
