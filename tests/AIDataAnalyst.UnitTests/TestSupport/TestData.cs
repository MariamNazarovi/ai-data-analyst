using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Models.Tabular;
using AIDataAnalyst.Infrastructure.FileProcessing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.UnitTests.TestSupport;

/// <summary>Builders for the tabular inputs the tests need.</summary>
public static class TestData
{
    public static string SampleSalesPath =>
        Path.Combine(AppContext.BaseDirectory, "TestData", "sample-sales.csv");

    /// <summary>Builds a table from a header row and rows of raw strings.</summary>
    public static TabularData Table(string[] headers, params string?[][] rows) =>
        new(headers, rows);

    /// <summary>
    /// Reads the committed sample file through the real CSV reader, so a profiler test over it also
    /// exercises the parsing the application actually uses.
    /// </summary>
    public static async Task<TabularData> LoadSampleSalesAsync()
    {
        var reader = new CsvFileReader(
            Options.Create(new DataProcessingOptions()),
            NullLogger<CsvFileReader>.Instance);

        await using var stream = File.OpenRead(SampleSalesPath);

        return await reader.ReadAsync(stream);
    }
}
