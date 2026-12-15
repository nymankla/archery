using System.Globalization;
using Archery.Data;
using aspire.ApiService.Infrastructure;
using Archery.Data.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace aspire.ApiService.Services;

public class MemberService(ArcheryDbContext db) : IMemberService
{
    internal const string DuplicatePersonnummerError = "A member with this personnummer already exists.";

    public async Task<IReadOnlyList<Member>> GetAllAsync(CancellationToken ct = default)
        => await db.Members.AsNoTracking()
            .OrderBy(m => m.LastName).ThenBy(m => m.FirstName)
            .ToListAsync(ct);

    public async Task<Member?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await db.Members.FindAsync([id], ct);

    public async Task<Result<Member>> CreateAsync(Member member, CancellationToken ct = default)
    {
        var personnummerResult = await NormalizeAndValidatePersonnummerAsync(member.Personnummer, null, ct);
        if (personnummerResult is not Success<string?>(var personnummer))
        {
            return new Invalid(personnummerResult.Errors);
        }

        member.Personnummer = personnummer;
        member.Id = Guid.NewGuid();
        db.Members.Add(member);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueConstraintViolation())
        {
            return new Invalid(DuplicatePersonnummerError);
        }
        return new Success<Member>(member);
    }

    private static void CopyEditableFields(Member input, Member member, string? personnummer)
    {
        member.FirstName = input.FirstName;
        member.LastName = input.LastName;
        member.Address = input.Address;
        member.Phone = input.Phone;
        member.Email = input.Email;
        member.Personnummer = personnummer;
        member.DateOfBirth = input.DateOfBirth;
        member.JoinDate = input.JoinDate;
        member.IsActive = input.IsActive;
        member.PreferredBowClass = input.PreferredBowClass;
    }

    public async Task<Result<Member>> UpdateAsync(Guid id, Member input, CancellationToken ct = default)
    {
        var member = await db.Members.FindAsync([id], ct);
        if (member is null)
        {
            return new NotFound("Member not found.");
        }

        var personnummerResult = await NormalizeAndValidatePersonnummerAsync(input.Personnummer, id, ct);
        if (personnummerResult is not Success<string?>(var personnummer))
        {
            return new Invalid(personnummerResult.Errors);
        }

        CopyEditableFields(input, member, personnummer);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueConstraintViolation())
        {
            return new Invalid(DuplicatePersonnummerError);
        }
        return new Success<Member>(member);
    }

    /// <summary>
    /// Deletes the member and, through cascades, their fees, competition registrations, results and
    /// training attendance. Deliberate for now; see the note on CompetitionResult in ArcheryDbContext.
    /// </summary>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var member = await db.Members.FindAsync([id], ct);
        if (member is null)
        {
            return false;
        }

        db.Members.Remove(member);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<ImportResult> ImportAsync(IFormFile file, CancellationToken ct = default)
    {
        var rows = SpreadsheetParser.Parse(file);
        var import = await MemberImport.StartAsync(db, ct);
        import.AddRows(rows);
        await db.SaveChangesAsync(ct);
        return import.Result;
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

        return SpreadsheetWriter.Write(format, "members", new ExportTable("Members", headers, rows));
    }

    private async Task<Result<string?>> NormalizeAndValidatePersonnummerAsync(string? personnummer, Guid? memberId, CancellationToken ct)
    {
        var normalizedResult = PersonnummerParser.Normalize(personnummer);
        if (normalizedResult is not Success<string?>(string normalized))
        {
            return normalizedResult;
        }

        var exists = await db.Members.AnyAsync(m => m.Personnummer == normalized && m.Id != memberId, ct);
        if (exists)
        {
            return new Invalid(DuplicatePersonnummerError);
        }

        return normalizedResult;
    }
}
