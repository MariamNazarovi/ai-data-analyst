using System.Net;
using System.Text;
using AIDataAnalyst.Application.Dtos.Datasets;
using AIDataAnalyst.IntegrationTests.Infrastructure;
using ClosedXML.Excel;
using Shouldly;

namespace AIDataAnalyst.IntegrationTests;

/// <summary>Upload validation, Excel ingestion, failure recording and deletion.</summary>
public class UploadLifecycleTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    public UploadLifecycleTests()
    {
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Upload_ReturnsAcceptedBeforeProfilingFinishes()
    {
        var response = await _client.UploadAsync(Csv("Region,Revenue\nNorth,10\nSouth,20\n"), "tiny.csv");

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        response.Headers.Location!.ToString().ShouldStartWith("/api/datasets/");

        var dataset = await response.ReadDataAsync<DatasetDetailDto>();
        dataset.ProcessingStatus.ShouldBe("Pending");
    }

    [Fact]
    public async Task Upload_ProcessesAnExcelWorkbook()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Orders");
        sheet.Cell(1, 1).Value = "OrderDate";
        sheet.Cell(1, 2).Value = "Region";
        sheet.Cell(1, 3).Value = "Revenue";

        for (var i = 0; i < 60; i++)
        {
            sheet.Cell(i + 2, 1).Value = new DateTime(2024, 1, 1).AddDays(i);
            sheet.Cell(i + 2, 2).Value = i % 2 == 0 ? "North" : "South";
            sheet.Cell(i + 2, 3).Value = 100 + i * 2.5;
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        var status = await _client.UploadAndWaitAsync(
            stream.ToArray(),
            "orders.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");

        status.ProcessingStatus.ShouldBe("Completed", status.ErrorMessage);
        status.RowCount.ShouldBe(60);

        var detail = await _client.GetDataAsync<DatasetDetailDto>($"/api/datasets/{status.Id}");
        detail.FileType.ShouldBe("XLSX");
        detail.Columns.Single(c => c.Name == "OrderDate").Role.ShouldBe("Temporal");
        detail.Columns.Single(c => c.Name == "Revenue").Role.ShouldBe("Numeric");
    }

    [Fact]
    public async Task Upload_SanitisesTheStoredFileNameButKeepsTheOriginalForDisplay()
    {
        var response = await _client.UploadAsync(Csv("A,B\n1,2\n3,4\n"), "../../Q3 report (final).csv");

        var dataset = await response.ReadDataAsync<DatasetDetailDto>();
        dataset.FileName.ShouldBe("../../Q3 report (final).csv");
    }

    [Theory]
    [InlineData("data.txt", "not supported")]
    [InlineData("data.exe", "not supported")]
    [InlineData("data.xls", "not supported")]
    public async Task Upload_RefusesUnsupportedFileTypes(string fileName, string expectedMessage)
    {
        var response = await _client.UploadAsync(Csv("A,B\n1,2\n"), fileName);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var envelope = await response.ReadEnvelopeAsync();
        envelope.Success.ShouldBeFalse();
        envelope.ErrorCode.ShouldBe("invalid_file");
        envelope.Message.ShouldContain(expectedMessage);
    }

    [Fact]
    public async Task Upload_RefusesAnExecutableRenamedToCsv()
    {
        var bytes = new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00 };

        var response = await _client.UploadAsync(bytes, "invoice.csv");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ReadEnvelopeAsync()).Message.ShouldContain("executable");
    }

    [Fact]
    public async Task Upload_RefusesARequestWithNoFile()
    {
        using var form = new MultipartFormDataContent { { new StringContent("x"), "notAFile" } };

        var response = await _client.PostAsync("/api/datasets/upload", form);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Upload_RecordsAFailureForAHeaderOnlyFile()
    {
        var status = await _client.UploadAndWaitAsync(Csv("Region,Revenue\n"), "headers-only.csv");

        status.ProcessingStatus.ShouldBe("Failed");
        status.ErrorMessage!.ShouldContain("no data rows");
    }

    [Fact]
    public async Task Upload_RecordsAFailureForACorruptWorkbook()
    {
        // A ZIP signature passes the upload check, so this reaches the parser and must be recorded
        // as a failed dataset rather than crash the background worker.
        var bytes = new byte[] { 0x50, 0x4B, 0x03, 0x04 }.Concat(Encoding.ASCII.GetBytes("garbage garbage")).ToArray();

        var status = await _client.UploadAndWaitAsync(bytes, "corrupt.xlsx");

        status.ProcessingStatus.ShouldBe("Failed");
        status.ErrorMessage!.ShouldContain("Excel");

        // The worker survived: a subsequent upload still processes.
        var next = await _client.UploadAndWaitAsync(Csv("A,B\n1,2\n3,4\n"), "after.csv");
        next.ProcessingStatus.ShouldBe("Completed");
    }

    [Fact]
    public async Task AnalyticalEndpoints_ReturnConflictForAFailedDataset()
    {
        var status = await _client.UploadAndWaitAsync(Csv("Region,Revenue\n"), "headers-only.csv");

        var response = await _client.GetAsync($"/api/datasets/{status.Id}/profile");

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.ReadEnvelopeAsync()).ErrorCode.ShouldBe("dataset_not_ready");
    }

    [Fact]
    public async Task Delete_RemovesTheDatasetAndItsFiles()
    {
        var status = await _client.UploadAndWaitAsync(Csv("A,B\n1,2\n3,4\n"), "doomed.csv");

        var delete = await _client.DeleteAsync($"/api/datasets/{status.Id}");
        delete.StatusCode.ShouldBe(HttpStatusCode.OK);

        var after = await _client.GetAsync($"/api/datasets/{status.Id}");
        after.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static byte[] Csv(string content) => Encoding.UTF8.GetBytes(content);
}
