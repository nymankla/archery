namespace aspire.ApiService.Services;

/// <summary>
/// One run of an import: adds or updates a record per spreadsheet row and collects the row errors. Nothing is saved;
/// that is up to the caller.
/// </summary>
internal abstract class SpreadsheetImport
{
    private readonly List<string> _errors = [];
    private int _added;
    private int _updated;

    public ImportResult Result => new(_added, _updated, _errors);

    /// <summary>Imports every row it can. A rejected row changes nothing and is reported with its row number.</summary>
    public void AddRows(IReadOnlyList<Dictionary<string, string>> rows)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            var rowNumber = i + 2; // Row 1 of the file is the header.
            switch (Import(rows[i]))
            {
                case RowAdded:
                    _added++;
                    break;
                case RowUpdated:
                    _updated++;
                    break;
                case RowRejected(var errors):
                    _errors.AddRange(errors.Select(error => $"Row {rowNumber}: {error}"));
                    break;
            }
        }
    }

    /// <summary>Adds or updates the row's record, or says why the row was rejected (and changes nothing).</summary>
    protected abstract RowOutcome Import(Dictionary<string, string> row);
}

/// <summary>What became of one spreadsheet row.</summary>
union RowOutcome(RowAdded, RowUpdated, RowRejected);

internal sealed record RowAdded;

internal sealed record RowUpdated;

internal sealed record RowRejected(IReadOnlyList<string> Errors);
