using Archery.Data;
using Archery.Data.Models;
using aspire.ApiService.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace aspire.ApiService.Services;

/// <summary>
/// One run of a member import. A row updates the member with the same email and birth date. Members are loaded once
/// instead of queried per row.
/// </summary>
internal sealed class MemberImport : SpreadsheetImport
{
    private readonly ArcheryDbContext _db;

    // Nothing makes email + birth date unique (twins sharing a parent's address), so a key can match several members.
    // Added members join the lookup, so a row repeated in the file updates.
    private readonly Dictionary<(string? Email, DateOnly DateOfBirth), List<Member>> _membersByKey;

    // Rows claim their personnummer as they are accepted, so a number repeated within the file is caught as well.
    private readonly Dictionary<string, Guid> _personnummerOwners;

    private MemberImport(ArcheryDbContext db, List<Member> membersWithEmail, Dictionary<string, Guid> personnummerOwners)
    {
        _db = db;
        _membersByKey = membersWithEmail.GroupBy(m => (m.Email, m.DateOfBirth)).ToDictionary(g => g.Key, g => g.ToList());
        _personnummerOwners = personnummerOwners;
    }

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

    protected override RowOutcome Import(Dictionary<string, string> row)
    {
        var parsed = MemberImportRow.Parse(row);
        if (parsed is not Success<MemberImportRow>(var input))
        {
            return new RowRejected(parsed.Errors);
        }

        var matches = FindMatches(input);
        if (matches.Count > 1)
        {
            return new RowRejected([$"matches {matches.Count} existing members."]);
        }

        return Save(input, matches.SingleOrDefault());
    }

    /// <summary>Updates the matching member, or adds a new one, once the personnummer is free to use.</summary>
    private RowOutcome Save(MemberImportRow input, Member? existing)
    {
        var member = existing ?? new Member { Id = Guid.NewGuid() };
        var claimed = ClaimPersonnummer(input.Personnummer, member);
        if (claimed is not Success<string?>(var personnummer))
        {
            return new RowRejected(claimed.Errors);
        }

        input.ApplyTo(member, personnummer);
        if (existing is not null)
        {
            return new RowUpdated();
        }

        AddNew(member);
        return new RowAdded();
    }

    private List<Member> FindMatches(MemberImportRow input)
        => input.Email is null ? [] : _membersByKey.GetValueOrDefault((input.Email, input.DateOfBirth)) ?? [];

    private void AddNew(Member member)
    {
        _db.Members.Add(member);
        if (member.Email is not null)
        {
            _membersByKey[(member.Email, member.DateOfBirth)] = [member];
        }
    }

    /// <summary>Validates the number and reserves it for the member, releasing the one the member had before.</summary>
    private Result<string?> ClaimPersonnummer(string? raw, Member member)
    {
        var result = PersonnummerParser.Normalize(raw);
        // Nothing to reserve when the number is invalid or left blank.
        if (result is not Success<string?>(string normalized))
        {
            return result;
        }

        if (_personnummerOwners.TryGetValue(normalized, out var owner) && owner != member.Id)
        {
            return new Invalid(MemberService.DuplicatePersonnummerError);
        }

        if (member.Personnummer is { } previous && previous != normalized)
        {
            _personnummerOwners.Remove(previous);
        }

        _personnummerOwners[normalized] = member.Id;
        return result;
    }
}
