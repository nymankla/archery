using Archery.Data.Models;
using aspire.ApiService.Infrastructure;

namespace aspire.ApiService.Services;

/// <summary>One spreadsheet row of a guest import.</summary>
internal sealed record ExternalParticipantImportRow
{
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public string? ClubAffiliation { get; init; }

    /// <summary>Reads the row, or says which required column is missing.</summary>
    public static Result<ExternalParticipantImportRow> Parse(Dictionary<string, string> row)
    {
        var firstName = row.Col("FirstName");
        var lastName = row.Col("LastName");
        if (string.IsNullOrWhiteSpace(firstName))
        {
            return new Invalid("FirstName is required.");
        }

        if (string.IsNullOrWhiteSpace(lastName))
        {
            return new Invalid("LastName is required.");
        }

        return new Success<ExternalParticipantImportRow>(new ExternalParticipantImportRow
        {
            FirstName = firstName,
            LastName = lastName,
            Email = SpreadsheetParser.NullIfEmpty(row.Col("Email")),
            Phone = SpreadsheetParser.NullIfEmpty(row.Col("Phone")),
            ClubAffiliation = SpreadsheetParser.NullIfEmpty(row.Col("ClubAffiliation"))
        });
    }

    /// <summary>Copies the row to a new or existing guest.</summary>
    public void ApplyTo(ExternalParticipant guest)
    {
        guest.FirstName = FirstName;
        guest.LastName = LastName;
        guest.Email = Email;
        guest.Phone = Phone;
        guest.ClubAffiliation = ClubAffiliation;
    }
}
