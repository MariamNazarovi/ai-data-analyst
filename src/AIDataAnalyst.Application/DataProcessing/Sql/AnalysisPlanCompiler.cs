using System.Globalization;
using System.Text;
using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.DataProcessing.Parsing;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Query;
using AIDataAnalyst.Domain.Enums;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Application.DataProcessing.Sql;

/// <summary>
/// Validates an analysis plan against a real schema and compiles it into parameterised SQL.
/// </summary>
/// <remarks>
/// <para>
/// This is where a language model's output stops being text and becomes a query, so it is where the
/// checking happens. Validation is not a formality: a plan naming a column that does not exist, or
/// asking for an average of a customer name, is rejected here with a message the user can act on,
/// rather than producing a confident answer to a question the data cannot support.
/// </para>
/// <para>
/// Compilation never concatenates model output into SQL. Column names are resolved to schema
/// entries and emitted as quoted identifiers that this codebase generated in the first place;
/// filter values become bound parameters. The model chooses the shape of the query; it cannot
/// choose the text of it.
/// </para>
/// </remarks>
public sealed class AnalysisPlanCompiler : IAnalysisPlanCompiler
{
    private const int DefaultTopN = 10;
    private const int DefaultSampleRows = 20;

    private readonly QuerySafetyOptions _options;

    public AnalysisPlanCompiler(IOptions<QuerySafetyOptions> options)
        : this(options.Value)
    {
    }

    public AnalysisPlanCompiler(QuerySafetyOptions options)
    {
        _options = options;
    }

    public PlanValidationResult Validate(AnalysisPlan plan, DatasetSchema schema)
    {
        if (!PlanIntents.All.Contains(plan.Intent))
        {
            return PlanValidationResult.Invalid($"'{plan.Intent}' is not a supported kind of question.");
        }

        if (plan.Intent == PlanIntents.Unsupported)
        {
            return PlanValidationResult.Invalid(
                plan.UnsupportedReason ?? "That question cannot be answered from this dataset.");
        }

        if (!PlanIntents.RequireQuery.Contains(plan.Intent))
        {
            return PlanValidationResult.Valid();
        }

        var targetCheck = ValidateTargetColumn(plan, schema);

        if (targetCheck is not null)
        {
            return targetCheck;
        }

        if (!string.IsNullOrWhiteSpace(plan.GroupByColumn) && schema.FindColumn(plan.GroupByColumn) is null)
        {
            return PlanValidationResult.Invalid(
                $"There is no column called '{plan.GroupByColumn}' to group by. " +
                $"Available columns: {DescribeColumns(schema)}.");
        }

        if (plan.Intent == PlanIntents.Trend)
        {
            var timeColumn = string.IsNullOrWhiteSpace(plan.TimeColumn) ? null : schema.FindColumn(plan.TimeColumn);

            if (timeColumn is null)
            {
                return PlanValidationResult.Invalid(
                    "A trend needs a date column, and none was identified in this dataset.");
            }

            if (timeColumn.Role != ColumnRole.Temporal)
            {
                return PlanValidationResult.Invalid(
                    $"'{timeColumn.Name}' is not a date column, so it cannot be used for a trend over time.");
            }
        }

        foreach (var filter in plan.Filters)
        {
            var column = schema.FindColumn(filter.Column);

            if (column is null)
            {
                return PlanValidationResult.Invalid(
                    $"The filter refers to a column called '{filter.Column}', which does not exist in this dataset.");
            }

            if (!FilterOperators.All.Contains(filter.Operator))
            {
                return PlanValidationResult.Invalid($"'{filter.Operator}' is not a supported filter operator.");
            }

            if (!FilterOperators.Unary.Contains(filter.Operator) && string.IsNullOrEmpty(filter.Value))
            {
                return PlanValidationResult.Invalid(
                    $"The filter on '{column.Name}' is missing a value to compare against.");
            }
        }

        return PlanValidationResult.Valid();
    }

    /// <summary>
    /// Checks that the aggregation makes sense for the column it is applied to. Averaging a product
    /// name is the single most common way a plan goes wrong, and it produces a number that looks
    /// real, so it is worth refusing explicitly.
    /// </summary>
    private static PlanValidationResult? ValidateTargetColumn(AnalysisPlan plan, DatasetSchema schema)
    {
        var needsTarget = plan.Intent is PlanIntents.Aggregate or PlanIntents.TopN or PlanIntents.Distribution
                          || plan.Intent == PlanIntents.Count
                          && string.Equals(plan.Aggregation, PlanAggregations.CountDistinct, StringComparison.OrdinalIgnoreCase);

        if (!needsTarget)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(plan.TargetColumn))
        {
            return PlanValidationResult.Invalid("The question did not identify which column to analyse.");
        }

        var column = schema.FindColumn(plan.TargetColumn);

        if (column is null)
        {
            return PlanValidationResult.Invalid(
                $"There is no column called '{plan.TargetColumn}' in this dataset. " +
                $"Available columns: {DescribeColumns(schema)}.");
        }

        if (plan.Intent == PlanIntents.Distribution)
        {
            return null;
        }

        var aggregation = plan.Aggregation ?? PlanAggregations.Average;

        if (!PlanAggregations.All.Contains(aggregation))
        {
            return PlanValidationResult.Invalid($"'{aggregation}' is not a supported aggregation.");
        }

        if (PlanAggregations.RequireNumeric.Contains(aggregation) && column.Role != ColumnRole.Numeric)
        {
            return PlanValidationResult.Invalid(
                $"'{column.Name}' holds {DescribeRole(column.Role)} values, so a {DescribeAggregation(aggregation)} " +
                "of it would not be meaningful. Try counting it instead, or pick a numeric column.");
        }

        if (string.Equals(aggregation, PlanAggregations.Median, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(plan.GroupByColumn))
        {
            return PlanValidationResult.Invalid(
                "A median per group is not supported. Ask for the median of the whole column, or use the average " +
                "for a per-group comparison.");
        }

        return null;
    }

    public CompiledQuery Compile(AnalysisPlan plan, DatasetSchema schema)
    {
        var parameters = new Dictionary<string, object?>();

        return plan.Intent switch
        {
            PlanIntents.Aggregate or PlanIntents.TopN => CompileAggregate(plan, schema, parameters),
            PlanIntents.Count => CompileCount(plan, schema, parameters),
            PlanIntents.Distribution => CompileDistribution(plan, schema, parameters),
            PlanIntents.Trend => CompileTrend(plan, schema, parameters),
            PlanIntents.Sample => CompileSample(plan, schema, parameters),
            _ => throw new InvalidOperationException(
                $"Intent '{plan.Intent}' is not answered by a query and must not be compiled.")
        };
    }

    private CompiledQuery CompileAggregate(
        AnalysisPlan plan,
        DatasetSchema schema,
        Dictionary<string, object?> parameters)
    {
        var target = schema.FindColumn(plan.TargetColumn!)!;
        var aggregation = plan.Aggregation ?? PlanAggregations.Average;
        var groupBy = string.IsNullOrWhiteSpace(plan.GroupByColumn) ? null : schema.FindColumn(plan.GroupByColumn);
        var where = BuildWhereClause(plan, schema, parameters);

        if (string.Equals(aggregation, PlanAggregations.Median, StringComparison.OrdinalIgnoreCase))
        {
            return CompileMedian(target, schema, where, parameters);
        }

        var aggregateExpression = BuildAggregateExpression(aggregation, target);
        var alias = BuildAggregateAlias(aggregation, target);
        var builder = new StringBuilder("SELECT ");

        if (groupBy is not null)
        {
            builder.Append(SqlIdentifier.Quote(groupBy.SqlName)).Append(" AS \"group\", ");
        }

        builder.Append(aggregateExpression).Append(" AS ").Append(SqlIdentifier.Quote(alias));
        builder.Append("\nFROM ").Append(SqlIdentifier.Quote(schema.TableName));
        builder.Append(where);

        if (groupBy is not null)
        {
            builder.Append("\nGROUP BY ").Append(SqlIdentifier.Quote(groupBy.SqlName));
            builder.Append("\nORDER BY ").Append(SqlIdentifier.Quote(alias))
                   .Append(plan.Descending ? " DESC" : " ASC");

            var limit = ClampLimit(plan.Limit ?? DefaultTopN);
            builder.Append("\nLIMIT ").Append(limit.ToString(CultureInfo.InvariantCulture));
        }

        var description = groupBy is null
            ? $"{DescribeAggregation(aggregation)} of {target.Name}"
            : $"{DescribeAggregation(aggregation)} of {target.Name} for each {groupBy.Name}, " +
              $"{(plan.Descending ? "highest" : "lowest")} first";

        return new CompiledQuery
        {
            Sql = builder.ToString(),
            Parameters = parameters,
            Description = description
        };
    }

    /// <summary>
    /// SQLite has no median function, so it is expressed as the average of the middle one or two
    /// values of the ordered set — which gives the same answer for both odd and even counts.
    /// </summary>
    private static CompiledQuery CompileMedian(
        SchemaColumn target,
        DatasetSchema schema,
        string where,
        Dictionary<string, object?> parameters)
    {
        var column = SqlIdentifier.Quote(target.SqlName);
        var table = SqlIdentifier.Quote(schema.TableName);
        var notNull = string.IsNullOrEmpty(where)
            ? $"WHERE {column} IS NOT NULL"
            : $"{where}\n  AND {column} IS NOT NULL";

        var sql =
            $"SELECT AVG({column}) AS \"median_{target.SqlName}\"\n" +
            $"FROM (\n" +
            $"  SELECT {column}\n" +
            $"  FROM {table}\n" +
            $"  {notNull.Replace("\n", "\n  ", StringComparison.Ordinal)}\n" +
            $"  ORDER BY {column}\n" +
            $"  LIMIT 2 - (SELECT COUNT(*) FROM {table} {notNull.Replace("\n", " ", StringComparison.Ordinal)}) % 2\n" +
            $"  OFFSET (SELECT (COUNT(*) - 1) / 2 FROM {table} {notNull.Replace("\n", " ", StringComparison.Ordinal)})\n" +
            $")";

        return new CompiledQuery
        {
            Sql = sql,
            Parameters = parameters,
            Description = $"median of {target.Name}"
        };
    }

    private CompiledQuery CompileCount(
        AnalysisPlan plan,
        DatasetSchema schema,
        Dictionary<string, object?> parameters)
    {
        var where = BuildWhereClause(plan, schema, parameters);
        var groupBy = string.IsNullOrWhiteSpace(plan.GroupByColumn) ? null : schema.FindColumn(plan.GroupByColumn);
        var isDistinct = string.Equals(plan.Aggregation, PlanAggregations.CountDistinct, StringComparison.OrdinalIgnoreCase);
        var target = string.IsNullOrWhiteSpace(plan.TargetColumn) ? null : schema.FindColumn(plan.TargetColumn);

        var expression = isDistinct && target is not null
            ? $"COUNT(DISTINCT {SqlIdentifier.Quote(target.SqlName)})"
            : "COUNT(*)";

        var alias = isDistinct && target is not null ? $"distinct_{target.SqlName}" : "row_count";
        var builder = new StringBuilder("SELECT ");

        if (groupBy is not null)
        {
            builder.Append(SqlIdentifier.Quote(groupBy.SqlName)).Append(" AS \"group\", ");
        }

        builder.Append(expression).Append(" AS ").Append(SqlIdentifier.Quote(alias));
        builder.Append("\nFROM ").Append(SqlIdentifier.Quote(schema.TableName));
        builder.Append(where);

        if (groupBy is not null)
        {
            builder.Append("\nGROUP BY ").Append(SqlIdentifier.Quote(groupBy.SqlName));
            builder.Append("\nORDER BY ").Append(SqlIdentifier.Quote(alias)).Append(" DESC");
            builder.Append("\nLIMIT ").Append(ClampLimit(plan.Limit ?? DefaultTopN).ToString(CultureInfo.InvariantCulture));
        }

        var description = groupBy is null ? "row count" : $"row count for each {groupBy.Name}";

        return new CompiledQuery { Sql = builder.ToString(), Parameters = parameters, Description = description };
    }

    private CompiledQuery CompileDistribution(
        AnalysisPlan plan,
        DatasetSchema schema,
        Dictionary<string, object?> parameters)
    {
        var target = schema.FindColumn(plan.TargetColumn!)!;
        var where = BuildWhereClause(plan, schema, parameters);
        var column = SqlIdentifier.Quote(target.SqlName);

        var sql =
            $"SELECT {column} AS \"value\", COUNT(*) AS \"count\"\n" +
            $"FROM {SqlIdentifier.Quote(schema.TableName)}{where}\n" +
            $"GROUP BY {column}\n" +
            $"ORDER BY \"count\" DESC\n" +
            $"LIMIT {ClampLimit(plan.Limit ?? 25).ToString(CultureInfo.InvariantCulture)}";

        return new CompiledQuery
        {
            Sql = sql,
            Parameters = parameters,
            Description = $"distribution of {target.Name}"
        };
    }

    private CompiledQuery CompileTrend(
        AnalysisPlan plan,
        DatasetSchema schema,
        Dictionary<string, object?> parameters)
    {
        var timeColumn = schema.FindColumn(plan.TimeColumn!)!;
        var granularity = NormaliseGranularity(plan.TimeGranularity);
        var period = BuildPeriodExpression(timeColumn, granularity);
        var where = BuildWhereClause(plan, schema, parameters);

        var target = string.IsNullOrWhiteSpace(plan.TargetColumn) ? null : schema.FindColumn(plan.TargetColumn);
        var aggregation = plan.Aggregation ?? (target is null ? PlanAggregations.Count : PlanAggregations.Sum);

        var expression = target is null || string.Equals(aggregation, PlanAggregations.Count, StringComparison.OrdinalIgnoreCase)
            ? "COUNT(*)"
            : BuildAggregateExpression(aggregation, target);

        var alias = target is null ? "row_count" : BuildAggregateAlias(aggregation, target);

        var sql =
            $"SELECT {period} AS \"period\", {expression} AS {SqlIdentifier.Quote(alias)}\n" +
            $"FROM {SqlIdentifier.Quote(schema.TableName)}{where}\n" +
            $"GROUP BY \"period\"\n" +
            $"ORDER BY \"period\" ASC\n" +
            $"LIMIT {ClampLimit(plan.Limit ?? 200).ToString(CultureInfo.InvariantCulture)}";

        var description = target is null
            ? $"row count by {granularity} of {timeColumn.Name}"
            : $"{DescribeAggregation(aggregation)} of {target.Name} by {granularity} of {timeColumn.Name}";

        return new CompiledQuery { Sql = sql, Parameters = parameters, Description = description };
    }

    private CompiledQuery CompileSample(
        AnalysisPlan plan,
        DatasetSchema schema,
        Dictionary<string, object?> parameters)
    {
        var where = BuildWhereClause(plan, schema, parameters);
        var orderBy = string.Empty;

        if (!string.IsNullOrWhiteSpace(plan.OrderByColumn))
        {
            var column = schema.FindColumn(plan.OrderByColumn);

            if (column is not null)
            {
                orderBy = $"\nORDER BY {SqlIdentifier.Quote(column.SqlName)} {(plan.Descending ? "DESC" : "ASC")}";
            }
        }

        var sql =
            $"SELECT *\nFROM {SqlIdentifier.Quote(schema.TableName)}{where}{orderBy}\n" +
            $"LIMIT {ClampLimit(plan.Limit ?? DefaultSampleRows).ToString(CultureInfo.InvariantCulture)}";

        return new CompiledQuery { Sql = sql, Parameters = parameters, Description = "matching rows" };
    }

    /// <summary>
    /// Builds the WHERE clause, binding every value as a parameter. Values arrive from a language
    /// model reading a user's question, so none of them are ever placed in the statement text.
    /// </summary>
    private static string BuildWhereClause(
        AnalysisPlan plan,
        DatasetSchema schema,
        Dictionary<string, object?> parameters)
    {
        if (plan.Filters.Count == 0)
        {
            return string.Empty;
        }

        var clauses = new List<string>(plan.Filters.Count);

        foreach (var filter in plan.Filters)
        {
            var column = schema.FindColumn(filter.Column);

            if (column is null)
            {
                continue;
            }

            var quoted = SqlIdentifier.Quote(column.SqlName);

            if (string.Equals(filter.Operator, FilterOperators.IsNull, StringComparison.OrdinalIgnoreCase))
            {
                clauses.Add($"{quoted} IS NULL");
                continue;
            }

            if (string.Equals(filter.Operator, FilterOperators.IsNotNull, StringComparison.OrdinalIgnoreCase))
            {
                clauses.Add($"{quoted} IS NOT NULL");
                continue;
            }

            var parameterName = $"@p{parameters.Count}";

            switch (filter.Operator.ToLowerInvariant())
            {
                case FilterOperators.Contains:
                    parameters[parameterName] = $"%{EscapeLikePattern(filter.Value!)}%";
                    clauses.Add($"{quoted} LIKE {parameterName} ESCAPE '\\'");
                    break;

                case FilterOperators.StartsWith:
                    parameters[parameterName] = $"{EscapeLikePattern(filter.Value!)}%";
                    clauses.Add($"{quoted} LIKE {parameterName} ESCAPE '\\'");
                    break;

                default:
                    parameters[parameterName] = CoerceValue(filter.Value!, column);
                    clauses.Add($"{quoted} {ToSqlOperator(filter.Operator)} {parameterName}");
                    break;
            }
        }

        return clauses.Count == 0 ? string.Empty : "\nWHERE " + string.Join("\n  AND ", clauses);
    }

    /// <summary>
    /// Binds a filter value with the type of the column it is compared against, so that a numeric
    /// comparison is not silently performed as a string comparison where "9" sorts above "10".
    /// </summary>
    private static object CoerceValue(string value, SchemaColumn column)
    {
        if (column.Role == ColumnRole.Numeric && ValueParser.TryParseNumber(value, out var number))
        {
            return number;
        }

        return value;
    }

    private static string EscapeLikePattern(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
             .Replace("%", "\\%", StringComparison.Ordinal)
             .Replace("_", "\\_", StringComparison.Ordinal);

    private static string ToSqlOperator(string planOperator) => planOperator.ToLowerInvariant() switch
    {
        FilterOperators.NotEqualTo => "<>",
        FilterOperators.GreaterThan => ">",
        FilterOperators.GreaterThanOrEqual => ">=",
        FilterOperators.LessThan => "<",
        FilterOperators.LessThanOrEqual => "<=",
        _ => "="
    };

    private static string BuildAggregateExpression(string aggregation, SchemaColumn column)
    {
        var quoted = SqlIdentifier.Quote(column.SqlName);

        return aggregation.ToLowerInvariant() switch
        {
            PlanAggregations.Sum => $"SUM({quoted})",
            PlanAggregations.Min => $"MIN({quoted})",
            PlanAggregations.Max => $"MAX({quoted})",
            PlanAggregations.Count => $"COUNT({quoted})",
            PlanAggregations.CountDistinct => $"COUNT(DISTINCT {quoted})",
            _ => $"AVG({quoted})"
        };
    }

    private static string BuildAggregateAlias(string aggregation, SchemaColumn column) =>
        aggregation.ToLowerInvariant() switch
        {
            PlanAggregations.Sum => $"total_{column.SqlName}",
            PlanAggregations.Min => $"min_{column.SqlName}",
            PlanAggregations.Max => $"max_{column.SqlName}",
            PlanAggregations.Count => $"count_{column.SqlName}",
            PlanAggregations.CountDistinct => $"distinct_{column.SqlName}",
            PlanAggregations.Median => $"median_{column.SqlName}",
            _ => $"average_{column.SqlName}"
        };

    /// <summary>
    /// Builds the period expression for a trend. Quarters have no strftime format specifier, so
    /// they are derived from the month.
    /// </summary>
    private static string BuildPeriodExpression(SchemaColumn column, string granularity)
    {
        var quoted = SqlIdentifier.Quote(column.SqlName);

        return granularity switch
        {
            "day" => $"strftime('%Y-%m-%d', {quoted})",
            "week" => $"strftime('%Y-W%W', {quoted})",
            "quarter" =>
                $"strftime('%Y', {quoted}) || '-Q' || CAST((CAST(strftime('%m', {quoted}) AS INTEGER) + 2) / 3 AS TEXT)",
            "year" => $"strftime('%Y', {quoted})",
            _ => $"strftime('%Y-%m', {quoted})"
        };
    }

    private static string NormaliseGranularity(string? granularity) =>
        granularity?.Trim().ToLowerInvariant() switch
        {
            "day" or "daily" => "day",
            "week" or "weekly" => "week",
            "quarter" or "quarterly" => "quarter",
            "year" or "yearly" or "annual" => "year",
            _ => "month"
        };

    private int ClampLimit(int limit) => Math.Clamp(limit, 1, _options.MaxRows);

    private static string DescribeAggregation(string aggregation) => aggregation.ToLowerInvariant() switch
    {
        PlanAggregations.Sum => "total",
        PlanAggregations.Min => "minimum",
        PlanAggregations.Max => "maximum",
        PlanAggregations.Count => "count",
        PlanAggregations.CountDistinct => "distinct count",
        PlanAggregations.Median => "median",
        _ => "average"
    };

    private static string DescribeRole(ColumnRole role) => role switch
    {
        ColumnRole.Categorical => "categorical",
        ColumnRole.Temporal => "date",
        ColumnRole.Boolean => "true/false",
        ColumnRole.Identifier => "identifier",
        ColumnRole.FreeText => "free-text",
        ColumnRole.Empty => "empty",
        _ => "non-numeric"
    };

    private static string DescribeColumns(DatasetSchema schema) =>
        string.Join(", ", schema.Columns.Take(15).Select(c => c.Name))
        + (schema.Columns.Count > 15 ? ", …" : string.Empty);
}
