using Archery.Data;
using Archery.Data.Models;
using aspire.ApiService.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace aspire.ApiService.Services;

/// <summary>
/// One run of a member import: adds or updates a member per row and collects the row errors. Nothing is saved; that is
/// up to the caller. Members are loaded once instead of queried per row.
/// </summary>
sealed class MemberImport
{
    readonly ArcheryDbContext _db;

    // Nothing makes email + birth date unique (twins sharing a parent's address), so a key can match several members.
    // Added members join the lookup, so a row repeated in the file updates.
    readonly Dictionary<(string? Email, DateOnly DateOfBirth), List<Member>> _membersByKey;

    // Rows claim their personnummer as they are accepted, so a number repeated within the file is caught as well.
    readonly Dictionary<string, Guid> _personnummerOwners;

    readonly List<string> _errors = [];
    int _imported;
    int _updated;

    MemberImport(ArcheryDbContext db, List<Member> membersWithEmail, Dictionary<string, Guid> personnummerOwners)
    {
        _db = db;
        _membersByKey = membersWithEmail.GroupBy(m => (m.Email, m.DateOfBirth)).ToDictionary(g => g.Key, g => g.ToList());
        _personnummerOwners = personnummerOwners;
    }

    public ImportResult Result => new(_imported, _updated, _errors);

    public static async Task<MemberImport> StartAsync(ArcheryDbContext db, CancellationToken ct)
    {
        var withEmail = await db.Members
            .Where(m => m.Email != null)
            .ToListAsync(ct);
        var personnummerOwners = await db.Members
            .Where(m => m.Personnummer != null)
            .ToDictionaryAsync(m => m.Personnummer!, m => m.Id, ct);

        return new MemberImport(db, withEmail, personnummerOwners);
    }

    /// <summary>Imports one row, or records why it was rejected. A rejected row changes nothing.</summary>
    public void Add(Dictionary<string, string> row, int rowNumber)
        => _errors.AddRange(TryAdd(row).Select(error => $"Row {rowNumber}: {error}"));

    /// <summary>Returns the reasons the row was rejected, empty when it was accepted.</summary>
    IReadOnlyList<string> TryAdd(Dictionary<string, string> row)
    {
        var parsed = MemberImportRow.Parse(row);
        if (!parsed.IsSuccess)
            return parsed.Errors;

        var input = parsed.Value!;
        var matches = FindMatches(input);
        if (matches.Count > 1)
            return [$"matches {matches.Count} existing members."];

        var existing = matches.SingleOrDefault();
        var member = existing ?? new Member { Id = Guid.NewGuid() };
        var personnummer = ClaimPersonnummer(input.Personnummer, member);
        if (!personnummer.IsSuccess)
            return personnummer.Errors;

        input.ApplyTo(member, personnummer.Value);
        if (existing is null)
            AddNew(member);
        else
            _updated++;
        return [];
    }

    List<Member> FindMatches(MemberImportRow input)
        => input.Email is null ? [] : _membersByKey.GetValueOrDefault((input.Email, input.DateOfBirth)) ?? [];

    void AddNew(Member member)
    {
        _db.Members.Add(member);
        if (member.Email is not null)
            _membersByKey[(member.Email, member.DateOfBirth)] = [member];
        _imported++;
    }

    /// <summary>Validates the number and reserves it for the member, releasing the one the member had before.</summary>
    Result<string?> ClaimPersonnummer(string? raw, Member member)
    {
        var result = PersonnummerParser.Normalize(raw);
        if (!result.IsSuccess || result.Value is not { } normalized)
            return result;

        if (_personnummerOwners.TryGetValue(normalized, out var owner) && owner != member.Id)
            return Result<string?>.Failure(MemberService.DuplicatePersonnummerError);

        if (member.Personnummer is { } previous && previous != normalized)
            _personnummerOwners.Remove(previous);
        _personnummerOwners[normalized] = member.Id;
        return result;
    }
}
