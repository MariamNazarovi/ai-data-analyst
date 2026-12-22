using System.Text.Json;
using AIDataAnalyst.Application.Abstractions.Persistence;
using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Domain.Entities;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.Domain.Exceptions;

namespace AIDataAnalyst.Application.Services;

/// <summary>
/// Loads and deserialises the stored profile for a dataset.
/// </summary>
/// <remarks>
/// Six services need the profile, and each would otherwise repeat the same three checks — does the
/// dataset exist, has it finished processing, did the profile deserialise — and get one of them
/// subtly wrong. Centralising it means the "not ready yet" case produces the same retryable 409
/// everywhere instead of a null-reference exception in whichever endpoint was written last.
/// </remarks>
public interface IDatasetProfileReader
{
    /// <exception cref="NotFoundException">No dataset with that id.</exception>
    /// <exception cref="DatasetNotReadyException">The dataset has not finished processing.</exception>
    Task<DatasetProfile> GetProfileAsync(Guid datasetId, CancellationToken cancellationToken = default);

    /// <summary>Loads the dataset together with its profile, for callers that need both.</summary>
    Task<(Dataset Dataset, DatasetProfile Profile)> GetDatasetWithProfileAsync(
        Guid datasetId,
        CancellationToken cancellationToken = default);
}

public sealed class DatasetProfileReader : IDatasetProfileReader
{
    /// <summary>
    /// Matches the options used when the profile was written, so a round trip is lossless.
    /// </summary>
    public static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IDatasetRepository _datasets;

    public DatasetProfileReader(IDatasetRepository datasets)
    {
        _datasets = datasets;
    }

    public async Task<DatasetProfile> GetProfileAsync(
        Guid datasetId,
        CancellationToken cancellationToken = default)
    {
        var (_, profile) = await GetDatasetWithProfileAsync(datasetId, cancellationToken);
        return profile;
    }

    public async Task<(Dataset Dataset, DatasetProfile Profile)> GetDatasetWithProfileAsync(
        Guid datasetId,
        CancellationToken cancellationToken = default)
    {
        var dataset = await _datasets.GetByIdAsync(datasetId, cancellationToken)
                      ?? throw new NotFoundException("Dataset", datasetId);

        if (dataset.ProcessingStatus != ProcessingStatus.Completed)
        {
            throw new DatasetNotReadyException(datasetId, dataset.ProcessingStatus);
        }

        if (string.IsNullOrWhiteSpace(dataset.ProfileJson))
        {
            throw new DatasetProcessingException(
                "This dataset completed processing but no profile was stored. Re-upload the file to rebuild it.");
        }

        DatasetProfile? profile;

        try
        {
            profile = JsonSerializer.Deserialize<DatasetProfile>(dataset.ProfileJson, SerializerOptions);
        }
        catch (JsonException ex)
        {
            throw new DatasetProcessingException(
                "The stored profile for this dataset could not be read. Re-upload the file to rebuild it.",
                ex);
        }

        if (profile is null)
        {
            throw new DatasetProcessingException(
                "The stored profile for this dataset is empty. Re-upload the file to rebuild it.");
        }

        return (dataset, profile);
    }
}
