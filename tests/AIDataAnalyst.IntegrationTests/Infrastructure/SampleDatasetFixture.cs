using AIDataAnalyst.Domain.Enums;
using Shouldly;

// The hosts share Serilog's static bootstrap logger and a background worker per host, and the
// scenarios read the state they create. Running collections one at a time keeps them independent.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace AIDataAnalyst.IntegrationTests.Infrastructure;

/// <summary>
/// Uploads the sample dataset once and shares the processed result across read-only tests.
/// </summary>
/// <remarks>
/// Profiling 1,500 rows takes a moment; doing it once per test class rather than once per test keeps
/// the suite fast without letting the tests depend on each other — nothing in this collection
/// modifies the shared dataset.
/// </remarks>
public sealed class SampleDatasetFixture : IAsyncLifetime
{
    public ApiFactory Factory { get; } = new();

    public HttpClient Client { get; private set; } = null!;

    public Guid DatasetId { get; private set; }

    public async Task InitializeAsync()
    {
        Client = Factory.CreateClient();

        var status = await Client.UploadAndWaitAsync(
            await File.ReadAllBytesAsync(ApiClientExtensions.SampleSalesPath),
            "sample-sales.csv");

        status.ProcessingStatus.ShouldBe(nameof(ProcessingStatus.Completed), status.ErrorMessage);

        DatasetId = status.Id;
    }

    public Task DisposeAsync()
    {
        Client.Dispose();
        Factory.Dispose();

        return Task.CompletedTask;
    }
}

[CollectionDefinition(Name)]
public sealed class SampleDatasetCollection : ICollectionFixture<SampleDatasetFixture>
{
    public const string Name = "Sample dataset";
}
