using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.DataProcessing.Profiling;
using AIDataAnalyst.Application.Models.Profiling;

namespace AIDataAnalyst.UnitTests.TestSupport;

/// <summary>
/// The profile of the committed sample dataset, computed once and shared across tests.
/// </summary>
/// <remarks>
/// A real profile is a better fixture than a hand-built one: it has the column mix, quality issues
/// and correlations that the components under test were designed for, and it cannot drift out of
/// step with what the profiler actually produces.
/// </remarks>
public static class SampleProfile
{
    private static readonly Lazy<DatasetProfile> Instance = new(() =>
    {
        var data = TestData.LoadSampleSalesAsync().GetAwaiter().GetResult();

        return new DataProfiler(new DataProcessingOptions()).Profile(data);
    });

    public static DatasetProfile Value => Instance.Value;
}
