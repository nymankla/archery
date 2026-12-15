using ClosedXML.Excel;
using CsvHelper;

namespace aspire.ApiService.Infrastructure;

public enum ExportFormat { Csv, Xlsx }

public static class ExportFormats
{
    /// <summary>Reads the <c>format</c> query value; anything other than <c>xlsx</c> means CSV.</summary>
    public static ExportFormat Parse(string? format)
        => string.Equals(format, "xlsx", StringComparison.OrdinalIgnoreCase) ? ExportFormat.Xlsx : ExportFormat.Csv;
}

public record ExportFile(string FileName, string ContentType, byte[] Content);

/// <summary>One sheet of an export: its name (used for .xlsx), the header row and the data rows.</summary>
public sealed record ExportTable(string SheetName, IReadOnlyList<string> Headers, IEnumerable<IReadOnlyList<string?>> Rows);

/// <summary>Writes tabular data to CSV or .xlsx bytes. Counterpart to <see cref="SpreadsheetParser"/>.</summary>
public static class SpreadsheetWriter
{
    private const string CsvContentType = "text/csv";
    private const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private static readonly char[] FormulaTriggerChars = ['=', '+', '-', '@', '\t', '\r'];
    private static readonly CsvWriterOptions CsvOptions = new()
    {
        Quoting = CsvQuoting.WhenNeededOrWhitespace,
        ValidateFieldCount = false
    };

    /// <summary>
    /// Neutralizes CSV/formula injection: a cell value starting with a spreadsheet
    /// formula-trigger character is prefixed with an apostrophe so Excel/LibreOffice
    /// render it as text instead of evaluating it as a formula when the export is opened.
    /// </summary>
    private static string SanitizeCell(string value)
        => value.Length > 0 && FormulaTriggerChars.Contains(value[0]) ? "'" + value : value;

    /// <summary>Writes headers/rows as CSV or .xlsx depending on <paramref name="format"/>, naming the file from <paramref name="fileNameWithoutExtension"/>.</summary>
    public static ExportFile Write(ExportFormat format, string fileNameWithoutExtension, ExportTable table)
    {
        var rowList = table.Rows as IReadOnlyList<IReadOnlyList<string?>> ?? table.Rows.ToList();
        return format == ExportFormat.Xlsx
            ? new ExportFile($"{fileNameWithoutExtension}.xlsx", XlsxContentType, WriteXlsx(table.SheetName, table.Headers, rowList))
            : new ExportFile($"{fileNameWithoutExtension}.csv", CsvContentType, WriteCsv(table.Headers, rowList));
    }

    public static byte[] WriteCsv(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string?>> rows)
    {
        using var stream = new MemoryStream();
        using (var csv = CsvWriter.Create(stream, CsvOptions, leaveOpen: true))
        {
            foreach (var header in headers)
            {
                csv.WriteField(header);
            }

            csv.EndRecord();

            foreach (var row in rows)
            {
                foreach (var cell in row)
                {
                    csv.WriteField(SanitizeCell(cell ?? string.Empty));
                }

                csv.EndRecord();
            }
        }
        return stream.ToArray();
    }

    public static byte[] WriteXlsx(string sheetName, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string?>> rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(sheetName);

        for (var col = 0; col < headers.Count; col++)
        {
            sheet.Cell(1, col + 1).Value = headers[col];
        }

        sheet.Row(1).Style.Font.Bold = true;

        var rowIndex = 2;
        foreach (var row in rows)
        {
            for (var col = 0; col < row.Count; col++)
            {
                sheet.Cell(rowIndex, col + 1).Value = SanitizeCell(row[col] ?? string.Empty);
            }

            rowIndex++;
        }

        sheet.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
