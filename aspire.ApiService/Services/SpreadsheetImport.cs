namespace aspire.ApiService.Services;

/// <summary>
/// One run of an import: adds or updates a record per spreadsheet row and collects the row errors. Nothing is saved;
/// that is up to the caller.
/// </summary>
abstract class SpreadsheetImport
{
    readonly List<string> _errors = [];

    protected int Imported { get; set; }
    protected int Updated { get; set; }

    public ImportResult Result => new(Imported, Updated, _errors);

    /// <summary>Imports every row it can. A rejected row changes nothing and is reported with its row number.</summary>
    public void AddRows(IReadOnlyList<Dictionary<string, string>> rows)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            var rowNumber = i + 2; // Row 1 of the file is the header.
            _errors.AddRange(TryAdd(rows[i]).Select(error => $"Row {rowNumber}: {error}"));
        }
    }

    /// <summary>Returns the reasons the row was rejected, empty when it was accepted.</summary>
    protected abstract IReadOnlyList<string> TryAdd(Dictionary<string, string> row);
}
