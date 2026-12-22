using System.Text;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.Domain.Exceptions;
using AIDataAnalyst.Infrastructure.FileProcessing;
using Microsoft.Extensions.Options;
using Shouldly;

namespace AIDataAnalyst.UnitTests.FileProcessing;

public class UploadValidatorTests
{
    private readonly UploadValidator _validator = new(Options.Create(new FileUploadOptions
    {
        MaxFileSizeBytes = 1024 * 1024,
        MinFileSizeBytes = 8,
        AllowedExtensions = new[] { ".csv", ".xlsx" }
    }));

    [Fact]
    public async Task ValidateAsync_AcceptsAPlainCsv()
    {
        using var content = Text("Region,Revenue\nNorth,100\n");

        var result = await _validator.ValidateAsync("sales.csv", content.Length, content);

        result.FileType.ShouldBe(DatasetFileType.Csv);
        result.SanitisedFileName.ShouldBe("sales.csv");
    }

    [Fact]
    public async Task ValidateAsync_AcceptsAnXlsxWithAZipSignature()
    {
        using var content = Bytes(0x50, 0x4B, 0x03, 0x04, 0, 0, 0, 0, 0, 0);

        var result = await _validator.ValidateAsync("Book1.xlsx", content.Length, content);

        result.FileType.ShouldBe(DatasetFileType.Xlsx);
    }

    [Theory]
    [InlineData("data.exe")]
    [InlineData("data.json")]
    [InlineData("data.xls")]
    [InlineData("data")]
    [InlineData("data.csv.exe")]
    public async Task ValidateAsync_RefusesUnsupportedExtensions(string fileName)
    {
        using var content = Text("a,b\n1,2\n");

        await Should.ThrowAsync<FileValidationException>(() =>
            _validator.ValidateAsync(fileName, content.Length, content));
    }

    [Fact]
    public async Task ValidateAsync_RefusesAFileOverTheSizeLimit()
    {
        using var content = Text("a,b\n1,2\n");

        var exception = await Should.ThrowAsync<FileValidationException>(() =>
            _validator.ValidateAsync("big.csv", 5 * 1024 * 1024, content));

        exception.Message.ShouldContain("MB");
    }

    [Fact]
    public async Task ValidateAsync_RefusesAnEmptyFile()
    {
        using var content = Text("");

        await Should.ThrowAsync<FileValidationException>(() =>
            _validator.ValidateAsync("empty.csv", 0, content));
    }

    [Fact]
    public async Task ValidateAsync_RefusesAnExecutableRenamedToCsv()
    {
        // The extension is a claim; the leading bytes are evidence. "MZ" is a Windows executable.
        using var content = Bytes(0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00);

        var exception = await Should.ThrowAsync<FileValidationException>(() =>
            _validator.ValidateAsync("invoice.csv", content.Length, content));

        exception.Message.ShouldContain("executable");
    }

    [Fact]
    public async Task ValidateAsync_RefusesAZipNamedAsCsv()
    {
        using var content = Bytes(0x50, 0x4B, 0x03, 0x04, 0, 0, 0, 0, 0, 0);

        var exception = await Should.ThrowAsync<FileValidationException>(() =>
            _validator.ValidateAsync("really-a-workbook.csv", content.Length, content));

        exception.Message.ShouldContain(".xlsx");
    }

    [Fact]
    public async Task ValidateAsync_RefusesAnXlsxWithoutAZipSignature()
    {
        using var content = Text("this is not a workbook at all");

        await Should.ThrowAsync<FileValidationException>(() =>
            _validator.ValidateAsync("fake.xlsx", content.Length, content));
    }

    [Fact]
    public async Task ValidateAsync_RefusesBinaryContentInACsv()
    {
        using var content = Bytes(0x61, 0x2C, 0x62, 0x00, 0x00, 0x0A, 0x31, 0x2C, 0x32, 0x0A);

        await Should.ThrowAsync<FileValidationException>(() =>
            _validator.ValidateAsync("binary.csv", content.Length, content));
    }

    [Fact]
    public async Task ValidateAsync_AcceptsUtf16Csv()
    {
        // UTF-16 text is full of null bytes and is still a legitimate CSV encoding.
        var bytes = new byte[] { 0xFF, 0xFE }.Concat(Encoding.Unicode.GetBytes("a,b\n1,2\n")).ToArray();
        using var content = new MemoryStream(bytes);

        var result = await _validator.ValidateAsync("unicode.csv", content.Length, content);

        result.FileType.ShouldBe(DatasetFileType.Csv);
    }

    [Fact]
    public async Task ValidateAsync_LeavesTheStreamWhereItFoundIt()
    {
        using var content = Text("Region,Revenue\nNorth,100\n");
        content.Position = 3;

        await _validator.ValidateAsync("sales.csv", content.Length, content);

        content.Position.ShouldBe(3);
    }

    [Theory]
    [InlineData("../../etc/passwd.csv", "passwd.csv")]
    [InlineData("..\\..\\windows\\system.csv", "system.csv")]
    [InlineData("/absolute/path/data.csv", "data.csv")]
    [InlineData("Q3 Sales (final) v2.csv", "Q3-Sales-final-v2.csv")]
    [InlineData("résumé.xlsx", "r-sum.xlsx")]
    [InlineData("data;rm -rf.csv", "data-rm-rf.csv")]
    [InlineData("<script>.csv", "script.csv")]
    [InlineData("....csv", "dataset.csv")]
    public void SanitiseFileName_StripsPathsAndUnsafeCharacters(string input, string expected)
    {
        _validator.SanitiseFileName(input).ShouldBe(expected);
    }

    [Fact]
    public void SanitiseFileName_PreservesTheExtensionInLowerCase()
    {
        _validator.SanitiseFileName("REPORT.CSV").ShouldBe("REPORT.csv");
    }

    [Fact]
    public void SanitiseFileName_CapsTheLength()
    {
        var result = _validator.SanitiseFileName(new string('a', 400) + ".csv");

        result.Length.ShouldBeLessThanOrEqualTo(124);
        result.ShouldEndWith(".csv");
    }

    private static MemoryStream Text(string value) => new(Encoding.UTF8.GetBytes(value));

    private static MemoryStream Bytes(params byte[] value) => new(value);
}
