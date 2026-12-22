using System.Diagnostics;
using System.Text.Json;
using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Abstractions.Persistence;
using AIDataAnalyst.Application.Abstractions.Services;
using AIDataAnalyst.Application.Dtos.Analysis;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Domain.Entities;
using AIDataAnalyst.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace AIDataAnalyst.Application.Services;

/// <summary>
/// Runs and stores AI analyses of a dataset.
/// </summary>
public sealed class AnalysisService : IAnalysisService
{
    private readonly IAnalysisRepository _analyses;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDatasetProfileReader _profiles;
    private readonly IAiAnalysisService _ai;
    private readonly ILogger<AnalysisService> _logger;

    public AnalysisService(
        IAnalysisRepository analyses,
        IUnitOfWork unitOfWork,
        IDatasetProfileReader profiles,
        IAiAnalysisService ai,
        ILogger<AnalysisService> logger)
    {
        _analyses = analyses;
        _unitOfWork = unitOfWork;
        _profiles = profiles;
        _ai = ai;
        _logger = logger;
    }

    /// <summary>
    /// Returns the stored analysis when one exists, and only calls the model when asked to refresh.
    /// </summary>
    /// <remarks>
    /// The profile a dataset is analysed from never changes — the upload is immutable — so a second
    /// analysis of the same dataset would spend tokens to produce the same brief. Re-running is an
    /// explicit choice, not the default.
    /// </remarks>
    public async Task<AnalysisDto> AnalyseAsync(
        Guid datasetId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        var (dataset, profile) = await _profiles.GetDatasetWithProfileAsync(datasetId, cancellationToken);

        if (!forceRefresh)
        {
            var existing = await _analyses.GetLatestAsync(datasetId, AnalysisKind.FullAnalysis, cancellationToken);

            if (existing is { Status: AnalysisStatus.Completed })
            {
                return ToDto(existing);
            }
        }

        var stopwatch = Stopwatch.StartNew();

        var analysis = new Analysis
        {
            DatasetId = datasetId,
            Kind = AnalysisKind.FullAnalysis,
            Status = AnalysisStatus.Running
        };

        var result = await _ai.AnalyseAsync(profile, dataset.FileName, cancellationToken);

        stopwatch.Stop();

        analysis.Status = AnalysisStatus.Completed;
        analysis.GeneratedBy = result.GeneratedBy;
        analysis.Model = result.Model;
        analysis.ExecutiveSummary = result.ExecutiveSummary;
        analysis.PayloadJson = JsonSerializer.Serialize(result, DatasetProfileReader.SerializerOptions);
        analysis.DurationMs = stopwatch.ElapsedMilliseconds;
        analysis.CompletedAt = DateTimeOffset.UtcNow;

        await _analyses.AddAsync(analysis, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Analysis {AnalysisId} for dataset {DatasetId} completed in {ElapsedMs}ms via {GeneratedBy}.",
            analysis.Id,
            datasetId,
            stopwatch.ElapsedMilliseconds,
            result.GeneratedBy);

        return ToDto(analysis, result);
    }

    public async Task<AnalysisDto?> GetLatestAsync(Guid datasetId, CancellationToken cancellationToken = default)
    {
        var analysis = await _analyses.GetLatestAsync(datasetId, AnalysisKind.FullAnalysis, cancellationToken);

        return analysis is null ? null : ToDto(analysis);
    }

    private static AnalysisDto ToDto(Analysis analysis)
    {
        var result = DeserialiseResult(analysis.PayloadJson);

        return ToDto(analysis, result);
    }

    private static AnalysisDto ToDto(Analysis analysis, DatasetAnalysisResult? result) => new()
    {
        Id = analysis.Id,
        DatasetId = analysis.DatasetId,
        Status = analysis.Status.ToString(),
        GeneratedBy = analysis.GeneratedBy.ToString(),
        Model = analysis.Model,
        ExecutiveSummary = result?.ExecutiveSummary ?? analysis.ExecutiveSummary ?? string.Empty,
        KeyInsights = MapInsights(result?.KeyInsights),
        DataQuality = MapInsights(result?.DataQualityFindings),
        Trends = result?.Trends
                     .Select(t => new TrendDto
                     {
                         Title = t.Title,
                         Detail = t.Detail,
                         Direction = t.Direction,
                         RelatedColumns = t.RelatedColumns
                     })
                     .ToArray()
                 ?? Array.Empty<TrendDto>(),
        Recommendations = result?.Recommendations
                              .Select(r => new RecommendationDto
                              {
                                  Title = r.Title,
                                  Detail = r.Detail,
                                  Priority = r.Priority,
                                  ExpectedImpact = r.ExpectedImpact
                              })
                              .ToArray()
                          ?? Array.Empty<RecommendationDto>(),
        CreatedAt = analysis.CreatedAt,
        DurationMs = analysis.DurationMs,
        PromptTokens = analysis.PromptTokens,
        CompletionTokens = analysis.CompletionTokens,
        FallbackReason = result?.FallbackReason
    };

    private static IReadOnlyList<InsightDto> MapInsights(IEnumerable<Insight>? insights) =>
        insights?
            .Select(i => new InsightDto
            {
                Title = i.Title,
                Detail = i.Detail,
                RelatedColumn = i.RelatedColumn,
                Category = i.Category
            })
            .ToArray()
        ?? Array.Empty<InsightDto>();

    /// <summary>
    /// Reads a stored payload, tolerating one written by an older shape of the model. A stored
    /// analysis that cannot be deserialised degrades to its summary rather than failing the request.
    /// </summary>
    private static DatasetAnalysisResult? DeserialiseResult(string? payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<DatasetAnalysisResult>(
                payloadJson,
                DatasetProfileReader.SerializerOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
