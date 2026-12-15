using System.Text;
using aspire.ApiService.Infrastructure;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;

namespace UnitTests;

public class SpreadsheetParserTests
{
    private static FormFile Upload(string content, string fileName = "upload.csv") => Upload(Encoding.UTF8.GetBytes(content), fileName);

    private static FormFile Upload(byte[] bytes, string fileName) => new(new MemoryStream(bytes), 0, bytes.Length, "file", fileName);

    [Fact]
    public void Csv_ReadsRowsByHeader()
    {
        var rows = SpreadsheetParser.Parse(Upload("Name,Email\nAnna,anna@example.se\nBo,bo@example.se\n"));

        Assert.Equal(2, rows.Count);
        Assert.Equal("Anna", rows[0]["Name"]);
        Assert.Equal("bo@example.se", rows[1]["Email"]);
    }

    [Fact]
    public void Csv_ColumnLookupIgnoresCase()
    {
        var rows = SpreadsheetParser.Parse(Upload("Name\nAnna\n"));

        Assert.Equal("Anna", rows[0]["NAME"]);
    }

    [Fact]
    public void Csv_TrimsHeadersAndValues()
    {
        var rows = SpreadsheetParser.Parse(Upload(" Name , Email \n Anna , anna@example.se \n"));

        Assert.Equal("Anna", rows[0]["Name"]);
        Assert.Equal("anna@example.se", rows[0]["Email"]);
    }

    [Fact]
    public void Csv_ReadsQuotedSeparatorsQuotesAndLineBreaks()
    {
        var rows = SpreadsheetParser.Parse(Upload("Name,Address\n\"Nyman, Anna\",\"Storgatan \"\"1\"\"\nLund\"\n"));

        Assert.Single(rows);
        Assert.Equal("Nyman, Anna", rows[0]["Name"]);
        Assert.Equal("Storgatan \"1\"\nLund", rows[0]["Address"]);
    }

    [Fact]
    public void Csv_ReadsSwedishCharactersAndSkipsTheByteOrderMark()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("Förnamn\nÅsa\n")).ToArray();

        var rows = SpreadsheetParser.Parse(Upload(bytes, "upload.csv"));

        Assert.Equal("Åsa", rows[0]["Förnamn"]);
    }

    [Fact]
    public void Csv_NonUtf8BytesReadAsReplacementCharacters()
    {
        // "Åsa" as Excel saves it on a Swedish Windows (Windows-1252). The row survives; the character does not.
        byte[] bytes = [.. Encoding.ASCII.GetBytes("Name\n"), 0xC5, .. Encoding.ASCII.GetBytes("sa\n")];

        var rows = SpreadsheetParser.Parse(Upload(bytes, "upload.csv"));

        Assert.Equal("�sa", rows[0]["Name"]);
    }

    [Fact]
    public void Csv_OnlyCommaSeparates()
    {
        // Imports have always been comma-only: a semicolon is data, so a file is never reinterpreted by guessing.
        var rows = SpreadsheetParser.Parse(Upload("Name;Email\nAnna;anna@example.se\n"));

        Assert.Equal("Anna;anna@example.se", rows[0]["Name;Email"]);
    }

    [Fact]
    public void Csv_ShortRowReadsMissingColumnsAsEmpty()
    {
        var rows = SpreadsheetParser.Parse(Upload("Name,Email\nAnna\n"));

        Assert.Equal("Anna", rows[0]["Name"]);
        Assert.Equal(string.Empty, rows[0]["Email"]);
    }

    [Fact]
    public void Csv_LongRowIgnoresExtraFields()
    {
        var rows = SpreadsheetParser.Parse(Upload("Name\nAnna,extra\n"));

        Assert.Equal("Anna", Assert.Single(rows[0]).Value);
    }

    [Fact]
    public void Csv_SkipsBlankLines()
    {
        var rows = SpreadsheetParser.Parse(Upload("Name\nAnna\n\nBo\n"));

        Assert.Equal(["Anna", "Bo"], rows.Select(r => r["Name"]));
    }

    [Fact]
    public void Csv_RepeatedHeaderKeepsTheFirstColumn()
    {
        var rows = SpreadsheetParser.Parse(Upload("Name,Name\nAnna,Bo\n"));

        Assert.Equal("Anna", rows[0]["Name"]);
    }

    [Fact]
    public void Csv_HeaderOnlyHasNoRows() => Assert.Empty(SpreadsheetParser.Parse(Upload("Name,Email\n")));

    [Theory]
    [InlineData("Anna", "Lund", null)]
    [InlineData("", "Lund", "Name")]
    [InlineData("  ", "", "Name")]
    [InlineData("Anna", " ", "Location")]
    public void FirstMissing_NamesTheFirstEmptyColumnInTheOrderAsked(string name, string location, string? expected)
    {
        var row = new Dictionary<string, string> { ["Name"] = name, ["Location"] = location };

        Assert.Equal(expected, row.FirstMissing("Name", "Location"));
    }

    [Fact]
    public void FirstMissing_CountsAnAbsentColumnAsMissing() =>
        Assert.Equal("RoundType", new Dictionary<string, string> { ["Name"] = "Anna" }.FirstMissing("Name", "RoundType"));

    [Fact]
    public void Csv_EmptyFileIsAFormatError()
    {
        var ex = Assert.Throws<SpreadsheetFormatException>(() => SpreadsheetParser.Parse(Upload(string.Empty)));

        Assert.Contains("upload.csv", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Csv_StrayQuoteIsAFormatError() => Assert.Throws<SpreadsheetFormatException>(() => SpreadsheetParser.Parse(Upload("Name,Email\nAn\"na,anna@example.se\n")));

    [Fact]
    public void Csv_UnclosedQuoteIsAFormatError() => Assert.Throws<SpreadsheetFormatException>(() => SpreadsheetParser.Parse(Upload("Name,Email\n\"Anna,anna@example.se\nBo,bo@example.se\n")));

    [Fact]
    public void Xlsx_ReadsRowsByHeader()
    {
        var bytes = SpreadsheetWriter.WriteXlsx("Members", ["Name", "Email"], [["Åsa", "asa@example.se"], ["Bo", null]]);

        var rows = SpreadsheetParser.Parse(Upload(bytes, "members.XLSX"));

        Assert.Equal(2, rows.Count);
        Assert.Equal("Åsa", rows[0]["name"]);
        Assert.Equal(string.Empty, rows[1]["Email"]);
    }

    [Fact]
    public void Xlsx_UnreadableFileIsAFormatError()
    {
        var ex = Assert.Throws<SpreadsheetFormatException>(() => SpreadsheetParser.Parse(Upload("not a workbook", "members.xlsx")));

        Assert.Contains("xlsx", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Col_ReturnsEmptyForAnAbsentColumn()
    {
        var row = new Dictionary<string, string> { ["Name"] = "Anna" };

        Assert.Equal("Anna", row.Col("Name"));
        Assert.Equal(string.Empty, row.Col("Email"));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData(" Anna ", "Anna")]
    public void NullIfEmpty_TrimsOrReturnsNull(string? input, string? expected) => Assert.Equal(expected, SpreadsheetParser.NullIfEmpty(input));
}

public class SpreadsheetWriterTests
{
    private static string Csv(IReadOnlyList<string> headers, params IReadOnlyList<string?>[] rows)
        => Encoding.UTF8.GetString(SpreadsheetWriter.WriteCsv(headers, rows)).ReplaceLineEndings("\n");

    [Fact]
    public void Csv_WritesHeadersThenRows() => Assert.Equal("Name,Email\nAnna,anna@example.se\n", Csv(["Name", "Email"], ["Anna", "anna@example.se"]));

    [Fact]
    public void Csv_WritesNullAsEmpty() => Assert.Equal("Name,Email\nAnna,\n", Csv(["Name", "Email"], ["Anna", null]));

    [Fact]
    public void Csv_QuotesSeparatorsQuotesAndLineBreaks()
    {
        Assert.Equal(
            "A,B,C\n\"x,y\",\"say \"\"hi\"\"\",\"one\ntwo\"\n",
            Csv(["A", "B", "C"], ["x,y", "say \"hi\"", "one\ntwo"]));
    }

    [Fact]
    public void Csv_QuotesValuesWithSurroundingSpaces() => Assert.Equal("A,B\n\" x\",\"y \"\n", Csv(["A", "B"], [" x", "y "]));

    [Theory]
    [InlineData("=1+1")]
    [InlineData("+46701234567")]
    [InlineData("-5")]
    [InlineData("@cmd")]
    public void Csv_NeutralizesFormulaTriggers(string value) => Assert.Equal($"A,B\n'{value},x\n", Csv(["A", "B"], [value, "x"]));

    [Fact]
    public void Csv_AllowsRowsOfDifferentLengths() => Assert.Equal("A,B\n1\n1,2,3\n", Csv(["A", "B"], ["1"], ["1", "2", "3"]));

    [Fact]
    public void Csv_IsUtf8WithoutAByteOrderMark()
    {
        var bytes = SpreadsheetWriter.WriteCsv(["Förnamn"], [["Åsa"]]);

        Assert.Equal((byte)'F', bytes[0]);
        Assert.Contains("Åsa", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void Csv_RoundTripsThroughTheParser()
    {
        var bytes = SpreadsheetWriter.WriteCsv(["Name", "Address"], [["Nyman, Åsa", "Storgatan \"1\"\nLund"]]);

        var rows = SpreadsheetParser.Parse(new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", "export.csv"));

        Assert.Equal("Nyman, Åsa", rows[0]["Name"]);
        Assert.Equal("Storgatan \"1\"\nLund", rows[0]["Address"].ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Xlsx_WritesBoldHeadersAndNeutralizesFormulaTriggers()
    {
        var bytes = SpreadsheetWriter.WriteXlsx("Members", ["Name"], [["=1+1"]]);

        using var workbook = new XLWorkbook(new MemoryStream(bytes));
        var sheet = workbook.Worksheet("Members");

        Assert.True(sheet.Cell(1, 1).Style.Font.Bold);
        // ClosedXML stores the leading apostrophe as Excel's quote prefix: the cell is text, not a formula.
        Assert.Equal("=1+1", sheet.Cell(2, 1).GetValue<string>());
        Assert.Equal(XLDataType.Text, sheet.Cell(2, 1).DataType);
        Assert.False(sheet.Cell(2, 1).HasFormula);
    }

    [Fact]
    public void Write_NamesTheFileAfterTheFormat()
    {
        var csv = SpreadsheetWriter.Write(ExportFormat.Csv, "members", new ExportTable("Members", ["Name"], [["Anna"]]));
        var xlsx = SpreadsheetWriter.Write(ExportFormat.Xlsx, "members", new ExportTable("Members", ["Name"], [["Anna"]]));

        Assert.Equal(("members.csv", "text/csv"), (csv.FileName, csv.ContentType));
        Assert.Equal("members.xlsx", xlsx.FileName);
        Assert.Contains("spreadsheetml", xlsx.ContentType, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("xlsx", ExportFormat.Xlsx)]
    [InlineData("XLSX", ExportFormat.Xlsx)]
    [InlineData("csv", ExportFormat.Csv)]
    [InlineData("other", ExportFormat.Csv)]
    [InlineData(null, ExportFormat.Csv)]
    public void ExportFormats_AnythingButXlsxIsCsv(string? input, ExportFormat expected) => Assert.Equal(expected, ExportFormats.Parse(input));
}
