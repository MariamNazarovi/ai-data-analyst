using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Abstractions.Persistence;
using AIDataAnalyst.Application.Abstractions.Sandbox;
using AIDataAnalyst.Application.Abstractions.Services;
using AIDataAnalyst.Application.DataProcessing.Sql;
using AIDataAnalyst.Application.Dtos.Chat;
using AIDataAnalyst.Application.Dtos.Sql;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.Domain.Exceptions;

namespace AIDataAnalyst.Application.Services;

/// <summary>
/// The SQL feature use cases: generate from a question, run a statement, describe the schema.
/// </summary>
public sealed class SqlAnalysisService : ISqlAnalysisService
{
    private readonly INaturalLanguageSqlService _sql;
    private readonly IDatasetSandboxReader _sandbox;
    private readonly IDatasetRepository _datasets;

    public SqlAnalysisService(
        INaturalLanguageSqlService sql,
        IDatasetSandboxReader sandbox,
        IDatasetRepository datasets)
    {
        _sql = sql;
        _sandbox = sandbox;
        _datasets = datasets;
    }

    public async Task<SqlQueryResponseDto> AskAsync(
        Guid datasetId,
        SqlQuestionRequestDto request,
        CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(datasetId, cancellationToken);

        var result = await _sql.GenerateAndExecuteAsync(datasetId, request.Question, cancellationToken);

        return ToDto(result);
    }

    public async Task<SqlQueryResponseDto> RunAsync(
        Guid datasetId,
        SqlExecuteRequestDto request,
        CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(datasetId, cancellationToken);

        var result = await _sql.ExecuteUserSqlAsync(datasetId, request.Sql, cancellationToken);

        return ToDto(result);
    }

    public async Task<SqlSchemaDto> GetSchemaAsync(Guid datasetId, CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(datasetId, cancellationToken);

        var schema = await _sandbox.GetSchemaAsync(datasetId, cancellationToken);

        return new SqlSchemaDto
        {
            DatasetId = datasetId,
            TableName = schema.TableName,
            RowCount = schema.RowCount,
            Columns = schema.Columns
                .Select(c => new SqlColumnDto
                {
                    Name = c.Name,
                    SqlName = c.SqlName,
                    SqlType = c.SqlType,
                    Role = c.Role.ToString()
                })
                .ToArray(),
            // The rules are returned with the schema so the UI can show what is allowed before a
            // user writes a query that is going to be refused.
            SafetyRules = SqlSafetyValidator.DescribeRules()
        };
    }

    private async Task EnsureReadyAsync(Guid datasetId, CancellationToken cancellationToken)
    {
        var dataset = await _datasets.GetByIdAsync(datasetId, cancellationToken)
                      ?? throw new NotFoundException("Dataset", datasetId);

        if (dataset.ProcessingStatus != ProcessingStatus.Completed)
        {
            throw new DatasetNotReadyException(datasetId, dataset.ProcessingStatus);
        }
    }

    private static SqlQueryResponseDto ToDto(SqlGenerationResult result) => new()
    {
        Question = result.Question,
        GeneratedSql = result.GeneratedSql,
        ExecutedSql = result.ExecutedSql,
        IsValid = result.IsValid,
        ValidationError = result.ValidationError,
        Explanation = result.Explanation,
        DurationMs = result.DurationMs,
        Result = result.Result is null
            ? null
            : new QueryResultDto
            {
                Columns = result.Result.Columns.Select(c => c.Name).ToArray(),
                Rows = result.Result.Rows,
                RowCount = result.Result.RowCount,
                Truncated = result.Result.Truncated
            }
    };
}
