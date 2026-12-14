using System.Globalization;
using Archery.Data;
using aspire.ApiService.Infrastructure;
using Archery.Data.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace aspire.ApiService.Services;

public class MemberService(ArcheryDbContext db) : IMemberService
{
    const string DuplicatePersonnummerError = "A member with this personnummer already exists.";

    public async Task<IReadOnlyList<Member>> GetAllAsync(CancellationToken ct = default)
        => await db.Members.AsNoTracking()
            .OrderBy(m => m.LastName).ThenBy(m => m.FirstName)
            .ToListAsync(ct);

    public async Task<Member?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await db.Members.FindAsync([id], ct);

    public async Task<Result<Member>> CreateAsync(Member member, CancellationToken ct = default)
    {
        var personnummerResult = await NormalizeAndValidatePersonnummerAsync(member.Personnummer, null, ct);
        if (!personnummerResult.IsSuccess)
            return Result<Member>.Failure(personnummerResult.Errors);

        member.Personnummer = personnummerResult.Value;
        member.Id = Guid.NewGuid();
        db.Members.Add(member);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueConstraintViolation())
        {
            return Result<Member>.Failure(DuplicatePersonnummerError);
        }
        return Result<Member>.Success(member);
    }

    public async Task<Result<Member>> UpdateAsync(Guid id, Member input, CancellationToken ct = default)
    {
        var member = await db.Members.FindAsync([id], ct);
        if (member is null) return Result<Member>.NotFound("Member not found.");
        member.FirstName = input.FirstName;
        member.LastName = input.LastName;
        member.Address = input.Address;
        member.Phone = input.Phone;
        member.Email = input.Email;
        var personnummerResult = await NormalizeAndValidatePersonnummerAsync(input.Personnummer, id, ct);
        if (!personnummerResult.IsSuccess)
            return Result<Member>.Failure(personnummerResult.Errors);

        member.Personnummer = personnummerResult.Value;
        member.DateOfBirth = input.DateOfBirth;
        member.JoinDate = input.JoinDate;
        member.IsActive = input.IsActive;
        member.PreferredBowClass = input.PreferredBowClass;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueConstraintViolation())
        {
            return Result<Member>.Failure(DuplicatePersonnummerError);
        }
        return Result<Member>.Success(member);
    }

    /// <summary>
    /// Deletes the member and, through cascades, their fees, competition registrations, results and
    /// training attendance. Deliberate for now; see the note on CompetitionResult in ArcheryDbContext.
    /// </summary>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var member = await db.Members.FindAsync([id], ct);
        if (member is null) return false;
        db.Members.Remove(member);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<ImportResult> ImportAsync(IFormFile file, CancellationToken ct = default)
    {
        var rows = SpreadsheetParser.Parse(file);

        // Nothing makes email + birth date unique (twins sharing a parent's address), so a key can
        // match several members. Those are reported rather than guessed at. Added rows join the
        // lookup, so a row repeated in the file updates.
        var withEmail = await db.Members
            .Where(m => m.Email != null)
            .ToListAsync(ct);
        var existingByKey = withEmail.GroupBy(m => (m.Email, m.DateOfBirth)).ToDictionary(g => g.Key, g => g.ToList());

        // Who owns each personnummer, loaded once instead of queried per row. Rows claim theirs as
        // they are accepted, so a number repeated within the file is caught as well.
        var personnummerOwners = await db.Members
            .Where(m => m.Personnummer != null)
            .ToDictionaryAsync(m => m.Personnummer!, m => m.Id, ct);

        var imported = 0;
        var updated = 0;
        var errors = new List<string>();

        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var rowNum = i + 2;

            var firstName = row.Col("FirstName");
            var lastName = row.Col("LastName");
            if (string.IsNullOrWhiteSpace(firstName))
            { errors.Add($"Row {rowNum}: FirstName is required."); continue; }
            if (string.IsNullOrWhiteSpace(lastName))
            { errors.Add($"Row {rowNum}: LastName is required."); continue; }
            if (!DateOnly.TryParse(row.Col("DateOfBirth"), out var dob))
            { errors.Add($"Row {rowNum}: Invalid DateOfBirth '{row.Col("DateOfBirth")}'."); continue; }

            var email = SpreadsheetParser.NullIfEmpty(row.Col("Email"));
            var personnummerRaw = SpreadsheetParser.NullIfEmpty(row.Col("Personnummer"));
            var joinDate = DateOnly.TryParse(row.Col("JoinDate"), out var jd) ? jd : DateOnly.FromDateTime(DateTime.Today);
            var isActive = bool.TryParse(row.Col("IsActive"), out var ia) ? ia : true;
            var bowClass = Enum.TryParse<BowClass>(row.Col("PreferredBowClass"), ignoreCase: true, out var bc) ? bc : BowClass.Recurve;
            var matches = email is not null ? existingByKey.GetValueOrDefault((email, dob)) ?? [] : [];
            if (matches.Count > 1)
            { errors.Add($"Row {rowNum}: matches {matches.Count} existing members."); continue; }

            var existing = matches.SingleOrDefault();
            var memberId = existing?.Id ?? Guid.NewGuid();
            if (!TryClaimPersonnummer(personnummerRaw, memberId, existing?.Personnummer, rowNum, out var normalizedPersonnummer))
                continue;

            if (existing != null)
            {
                existing.FirstName = firstName;
                existing.LastName = lastName;
                existing.Phone = SpreadsheetParser.NullIfEmpty(row.Col("Phone"));
                existing.Address = SpreadsheetParser.NullIfEmpty(row.Col("Address"));
                existing.Email = email;
                existing.Personnummer = normalizedPersonnummer;
                existing.JoinDate = joinDate;
                existing.IsActive = isActive;
                existing.PreferredBowClass = bowClass;
                updated++;
            }
            else
            {
                var added = new Member
                {
                    Id = memberId,
                    FirstName = firstName,
                    LastName = lastName,
                    Email = email,
                    Personnummer = normalizedPersonnummer,
                    Phone = SpreadsheetParser.NullIfEmpty(row.Col("Phone")),
                    Address = SpreadsheetParser.NullIfEmpty(row.Col("Address")),
                    DateOfBirth = dob,
                    JoinDate = joinDate,
                    IsActive = isActive,
                    PreferredBowClass = bowClass
                };
                db.Members.Add(added);
                if (email is not null)
                    existingByKey[(email, dob)] = [added];
                imported++;
            }
        }

        await db.SaveChangesAsync(ct);
        return new ImportResult(imported, updated, errors);

        bool TryClaimPersonnummer(string? raw, Guid memberId, string? previous, int rowNumber, out string? normalized)
        {
            var result = PersonnummerParser.Normalize(raw);
            normalized = result.Value;
            if (!result.IsSuccess)
            {
                errors.AddRange(result.Errors.Select(error => $"Row {rowNumber}: {error}"));
                return false;
            }

            if (normalized is null)
                return true;

            if (personnummerOwners.TryGetValue(normalized, out var owner) && owner != memberId)
            {
                errors.Add($"Row {rowNumber}: {DuplicatePersonnummerError}");
                return false;
            }

            if (previous is not null && previous != normalized)
                personnummerOwners.Remove(previous);
            personnummerOwners[normalized] = memberId;
            return true;
        }
    }

    public async Task<ExportFile> ExportAsync(ExportFormat format, CancellationToken ct = default)
    {
        var members = await GetAllAsync(ct);

        string[] headers = ["First Name", "Last Name", "Personnummer", "Date of Birth", "Address", "Phone", "Email", "Join Date", "Bow Class", "Status"];
        var rows = members.Select(m => (IReadOnlyList<string?>)[
            m.FirstName,
            m.LastName,
            m.Personnummer,
            m.DateOfBirth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            m.Address,
            m.Phone,
            m.Email,
            m.JoinDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            m.PreferredBowClass.ToString(),
            m.IsActive ? "Active" : "Inactive"
        ]);

        return SpreadsheetWriter.Write(format, "members", "Members", headers, rows);
    }

    async Task<Result<string?>> NormalizeAndValidatePersonnummerAsync(string? personnummer, Guid? memberId, CancellationToken ct)
    {
        var normalizedResult = PersonnummerParser.Normalize(personnummer);
        if (!normalizedResult.IsSuccess)
            return Result<string?>.Failure(normalizedResult.Errors);

        var normalized = normalizedResult.Value;
        if (normalized is null)
            return normalizedResult;

        var exists = await db.Members.AnyAsync(m => m.Personnummer == normalized && m.Id != memberId, ct);
        if (exists)
            return Result<string?>.Failure(DuplicatePersonnummerError);

        return normalizedResult;
    }
}
