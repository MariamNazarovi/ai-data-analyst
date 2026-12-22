using AIDataAnalyst.Application.Dtos.Sql;

namespace AIDataAnalyst.Application.Abstractions.Services;

public interface ISqlAnalysisService
{
    /// <summary>Generates SQL from a question, validates, executes and explains it.</summary>
    Task<SqlQueryResponseDto> AskAsync(
        Guid datasetId,
        SqlQuestionRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>Validates, executes and explains SQL supplied by the user.</summary>
    Task<SqlQueryResponseDto> RunAsync(
        Guid datasetId,
        SqlExecuteRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>The sandbox schema, so the UI can show what is available to query.</summary>
    Task<SqlSchemaDto> GetSchemaAsync(Guid datasetId, CancellationToken cancellationToken = default);
}
