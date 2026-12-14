using Archery.Data.Models;
using aspire.ApiService.Infrastructure;

namespace aspire.ApiService.Services;

/// <summary>One spreadsheet row of a member import. The personnummer is as written, not yet validated.</summary>
sealed record MemberImportRow
{
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public required DateOnly DateOfBirth { get; init; }
    public required DateOnly JoinDate { get; init; }
    public required bool IsActive { get; init; }
    public required BowClass PreferredBowClass { get; init; }
    public string? Email { get; init; }
    public string? Personnummer { get; init; }
    public string? Phone { get; init; }
    public string? Address { get; init; }

    /// <summary>Reads the row, or says which required column is wrong. Optional columns fall back to a default.</summary>
    public static Result<MemberImportRow> Parse(Dictionary<string, string> row)
    {
        var firstName = row.Col("FirstName");
        var lastName = row.Col("LastName");
        if (string.IsNullOrWhiteSpace(firstName))
            return Result<MemberImportRow>.Failure("FirstName is required.");
        if (string.IsNullOrWhiteSpace(lastName))
            return Result<MemberImportRow>.Failure("LastName is required.");
        if (!DateOnly.TryParse(row.Col("DateOfBirth"), out var dateOfBirth))
            return Result<MemberImportRow>.Failure($"Invalid DateOfBirth '{row.Col("DateOfBirth")}'.");

        return Result<MemberImportRow>.Success(new MemberImportRow
        {
            FirstName = firstName,
            LastName = lastName,
            DateOfBirth = dateOfBirth,
            JoinDate = DateOnly.TryParse(row.Col("JoinDate"), out var joined) ? joined : DateOnly.FromDateTime(DateTime.Today),
            IsActive = !bool.TryParse(row.Col("IsActive"), out var active) || active,
            PreferredBowClass = Enum.TryParse<BowClass>(row.Col("PreferredBowClass"), ignoreCase: true, out var bow) ? bow : BowClass.Recurve,
            Email = SpreadsheetParser.NullIfEmpty(row.Col("Email")),
            Personnummer = SpreadsheetParser.NullIfEmpty(row.Col("Personnummer")),
            Phone = SpreadsheetParser.NullIfEmpty(row.Col("Phone")),
            Address = SpreadsheetParser.NullIfEmpty(row.Col("Address"))
        });
    }

    /// <summary>Copies the row to a new or existing member, with the personnummer in its validated form.</summary>
    public void ApplyTo(Member member, string? normalizedPersonnummer)
    {
        member.FirstName = FirstName;
        member.LastName = LastName;
        member.Email = Email;
        member.Personnummer = normalizedPersonnummer;
        member.Phone = Phone;
        member.Address = Address;
        member.DateOfBirth = DateOfBirth;
        member.JoinDate = JoinDate;
        member.IsActive = IsActive;
        member.PreferredBowClass = PreferredBowClass;
    }
}
