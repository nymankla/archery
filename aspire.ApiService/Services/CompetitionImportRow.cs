using Archery.Data.Models;
using aspire.ApiService.Infrastructure;

namespace aspire.ApiService.Services;

/// <summary>One spreadsheet row of a competition import.</summary>
sealed record CompetitionImportRow
{
    public required string Name { get; init; }
    public required DateOnly Date { get; init; }
    public required string Location { get; init; }
    public required string RoundType { get; init; }
    public required CompetitionType Type { get; init; }
    public string? Description { get; init; }

    /// <summary>Reads the row, or says which required column is wrong. An unknown type becomes indoor.</summary>
    public static Result<CompetitionImportRow> Parse(Dictionary<string, string> row)
    {
        var name = row.Col("Name");
        var location = row.Col("Location");
        var roundType = row.Col("RoundType");
        if (string.IsNullOrWhiteSpace(name))
            return Result<CompetitionImportRow>.Failure("Name is required.");
        if (string.IsNullOrWhiteSpace(location))
            return Result<CompetitionImportRow>.Failure("Location is required.");
        if (string.IsNullOrWhiteSpace(roundType))
            return Result<CompetitionImportRow>.Failure("RoundType is required.");
        if (!DateOnly.TryParse(row.Col("Date"), out var date))
            return Result<CompetitionImportRow>.Failure("Date is required.");

        return Result<CompetitionImportRow>.Success(new CompetitionImportRow
        {
            Name = name,
            Date = date,
            Location = location,
            RoundType = roundType,
            Type = Enum.TryParse<CompetitionType>(row.Col("Type"), ignoreCase: true, out var type) ? type : CompetitionType.Indoor,
            Description = SpreadsheetParser.NullIfEmpty(row.Col("Description"))
        });
    }

    /// <summary>Copies the row to a new or existing competition.</summary>
    public void ApplyTo(Competition competition)
    {
        competition.Name = Name;
        competition.Date = Date;
        competition.Location = Location;
        competition.RoundType = RoundType;
        competition.Type = Type;
        competition.Description = Description;
    }
}
