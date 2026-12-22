using System.Text;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.Domain.Exceptions;
using AIDataAnalyst.Infrastructure.FileProcessing;
using ClosedXML.Excel;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;

namespace AIDataAnalyst.UnitTests.FileProcessing;

public class CsvFileReaderTests
{
    [Fact]
    public async Task ReadAsync_ReadsHeadersAndRows()
    {
        var data = await Read("Region,Revenue\nNorth,100\nSouth,200\n");

        data.Headers.ShouldBe(new[] { "Region", "Revenue" });
        data.RowCount.ShouldBe(2);
        data.Rows[1].ShouldBe(new string?[] { "South", "200" });
    }

    [Theory]
    [InlineData(';')]
    [InlineData('\t')]
    [InlineData('|')]
    public async Task ReadAsync_DetectsTheDelimiter(char delimiter)
    {
        // Semicolon is the default export delimiter across much of Europe. Assuming a comma would
        // read the whole row as a single column.
        var data = await Read($"Region{delimiter}Revenue\nNorth{delimiter}1,5\n");

        data.ColumnCount.ShouldBe(2);
        data.Rows[0][0].ShouldBe("North");
    }

    [Fact]
    public async Task ReadAsync_HandlesQuotedFieldsContainingTheDelimiter()
    {
        var data = await Read("Name,City\n\"Smith, John\",\"London\"\n");

        data.Rows[0][0].ShouldBe("Smith, John");
    }

    [Fact]
    public async Task ReadAsync_StripsTheUtf8ByteOrderMark()
    {
        // Excel writes a BOM. Left in place, the first column would be called "﻿Region" and
        // every lookup by name would fail.
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("Region,Revenue\nNorth,1\n"));

        var data = await Read(bytes.ToArray());

        data.Headers[0].ShouldBe("Region");
    }

    [Fact]
    public async Task ReadAsync_FillsShortRowsWithNulls()
    {
        var data = await Read("A,B,C\n1,2\n");

        data.Rows[0].ShouldBe(new string?[] { "1", "2", null });
    }

    [Fact]
    public async Task ReadAsync_NamesBlankHeaders()
    {
        var data = await Read("A,,C\n1,2,3\n");

        data.Headers[1].ShouldBe("Column 2");
    }

    [Fact]
    public async Task ReadAsync_StopsAtTheRowLimitAndSaysSo()
    {
        var csv = "N\n" + string.Join('\n', Enumerable.Range(1, 50));

        var data = await Read(csv, new DataProcessingOptions { MaxRows = 10 });

        data.RowCount.ShouldBe(10);
        data.Truncated.ShouldBeTrue();
    }

    [Fact]
    public async Task ReadAsync_RefusesAnEmptyFile()
    {
        await Should.ThrowAsync<DatasetProcessingException>(() => Read(""));
    }

    [Fact]
    public void FileType_IsCsv()
    {
        CreateReader().FileType.ShouldBe(DatasetFileType.Csv);
    }

    private static Task<Application.Models.Tabular.TabularData> Read(
        string content,
        DataProcessingOptions? options = null) =>
        Read(Encoding.UTF8.GetBytes(content), options);

    private static async Task<Application.Models.Tabular.TabularData> Read(
        byte[] content,
        DataProcessingOptions? options = null)
    {
        await using var stream = new MemoryStream(content);

        return await CreateReader(options).ReadAsync(stream);
    }

    private static CsvFileReader CreateReader(DataProcessingOptions? options = null) =>
        new(Options.Create(options ?? new DataProcessingOptions()), NullLogger<CsvFileReader>.Instance);
}

public class ExcelFileReaderTests
{
    [Fact]
    public async Task ReadAsync_ReadsTheFirstWorksheet()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Sales");
        sheet.Cell(1, 1).Value = "Region";
        sheet.Cell(1, 2).Value = "Revenue";
        sheet.Cell(2, 1).Value = "North";
        sheet.Cell(2, 2).Value = 1234.5;
        sheet.Cell(3, 1).Value = "South";
        sheet.Cell(3, 2).Value = 99;

        var data = await Read(workbook);

        data.Headers.ShouldBe(new[] { "Region", "Revenue" });
        data.RowCount.ShouldBe(2);
        data.Rows[0].ShouldBe(new string?[] { "North", "1234.5" });
    }

    [Fact]
    public async Task ReadAsync_WritesDatesAsIso8601()
    {
        // Excel stores dates as serial numbers. Reading the raw value would give 45366; reading the
        // formatted string would give whatever locale the author used. ISO is unambiguous.
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Orders");
        sheet.Cell(1, 1).Value = "OrderDate";
        sheet.Cell(2, 1).Value = new DateTime(2024, 3, 15);
        sheet.Cell(3, 1).Value = new DateTime(2024, 3, 15, 14, 30, 0);

        var data = await Read(workbook);

        data.Rows[0][0].ShouldBe("2024-03-15");
        data.Rows[1][0].ShouldBe("2024-03-15 14:30:00");
    }

    [Fact]
    public async Task ReadAsync_SkipsBlankRowsInsideTheUsedRange()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Data");
        sheet.Cell(1, 1).Value = "A";
        sheet.Cell(2, 1).Value = "1";
        sheet.Cell(4, 1).Value = "3";

        var data = await Read(workbook);

        data.RowCount.ShouldBe(2);
    }

    [Fact]
    public async Task ReadAsync_ReadsBooleansAsText()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Flags");
        sheet.Cell(1, 1).Value = "Active";
        sheet.Cell(2, 1).Value = true;

        var data = await Read(workbook);

        data.Rows[0][0].ShouldBe("true");
    }

    [Fact]
    public async Task ReadAsync_RefusesAnEmptyWorksheet()
    {
        using var workbook = new XLWorkbook();
        workbook.AddWorksheet("Empty");

        await Should.ThrowAsync<DatasetProcessingException>(() => Read(workbook));
    }

    [Fact]
    public async Task ReadAsync_RefusesContentThatIsNotAWorkbook()
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("not a workbook"));

        await Should.ThrowAsync<DatasetProcessingException>(() => CreateReader().ReadAsync(stream));
    }

    private static async Task<Application.Models.Tabular.TabularData> Read(XLWorkbook workbook)
    {
        await using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;

        return await CreateReader().ReadAsync(stream);
    }

    private static ExcelFileReader CreateReader() =>
        new(Options.Create(new DataProcessingOptions()), NullLogger<ExcelFileReader>.Instance);
}
