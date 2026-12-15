using ClosedXML.Excel;
using CsvHelper;

namespace aspire.ApiService.Infrastructure;

/// <summary>The upload is not a readable CSV or .xlsx file.</summary>
public sealed class SpreadsheetFormatException(string message, Exception inner) : Exception(message, inner);

public static class SpreadsheetParser
{
    // Comma only and strict: left to its defaults, CsvHelper guesses the separator and repairs bad quoting,
    // which would import a damaged file as wrong data instead of rejecting it.
    private static readonly CsvReaderOptions CsvOptions = new()
    {
        Separator = ',',
        MalformedData = CsvMalformedDataHandling.Throw
    };

    /// <summary>Parses a CSV or .xlsx upload into rows. Each row is a case-insensitive column→value map.</summary>
    public static List<Dictionary<string, string>> Parse(IFormFile file)
    {
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        using var stream = file.OpenReadStream();
        try
        {
            return ext == ".xlsx" ? ParseXlsx(stream) : ParseCsv(stream);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new SpreadsheetFormatException($"Could not parse '{file.FileName}' as {(ext == ".xlsx" ? "xlsx" : "CSV")}.", ex);
        }
    }

    private static List<Dictionary<string, string>> ParseCsv(Stream stream)
    {
        using var csv = CsvReader.Create(stream, CsvOptions);

        var headers = csv.Headers;
        if (headers.Count == 0)
        {
            throw new InvalidDataException("The file has no header row.");
        }

        var rows = new List<Dictionary<string, string>>();
        while (csv.Read())
        {
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var header in headers)
            {
                row[header.Trim()] = csv.GetString(header).Trim();
            }

            rows.Add(row);
        }
        return rows;
    }

    private static List<Dictionary<string, string>> ParseXlsx(Stream stream)
    {
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheets.First();
        var headers = sheet.Row(1).CellsUsed()
            .Select(c => c.GetValue<string>().Trim())
            .ToList();

        return sheet.RowsUsed().Skip(1).Select(row =>
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < headers.Count; i++)
            {
                dict[headers[i]] = row.Cell(i + 1).GetValue<string>().Trim();
            }

            return dict;
        }).ToList();
    }

    /// <summary>Gets a column value, returning empty string when the column is absent.</summary>
    public static string Col(this Dictionary<string, string> row, string key)
        => row.TryGetValue(key, out var v) ? v : string.Empty;

    /// <summary>The first of the columns that is empty or absent in the row, or null when every one has a value.</summary>
    public static string? FirstMissing(this Dictionary<string, string> row, params string[] columns)
        => columns.FirstOrDefault(column => string.IsNullOrWhiteSpace(row.Col(column)));

    /// <summary>Returns null for whitespace-only strings, otherwise the trimmed value.</summary>
    public static string? NullIfEmpty(string? s)
        => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
