using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AIDataAnalyst.Application.Abstractions.Sandbox;
using AIDataAnalyst.Application.Abstractions.Storage;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.DataProcessing.Parsing;
using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Application.Models.Query;
using AIDataAnalyst.Application.Models.Tabular;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.Domain.Exceptions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Infrastructure.Sandbox;

/// <summary>
/// Gives each dataset its own single-table SQLite database, and runs every analytical query there.
/// </summary>
/// <remarks>
/// <para>
/// This is the structural half of the SQL-safety story, and the reason the natural-language SQL
/// feature is defensible rather than reckless. Generated queries never touch the application
/// database. They run against a file containing one table — this dataset, and nothing else — opened
/// on a read-only connection with <c>PRAGMA query_only</c> set. There is no users table to read, no
/// other dataset to cross-reference, and no write path to abuse. A statement that somehow defeated
/// the safety validator would still have nothing to reach.
/// </para>
/// <para>
/// Materialising also buys correctness and speed for free. Values are inserted with the storage
/// class implied by their inferred type, so <c>ORDER BY revenue</c> sorts numerically instead of
/// lexicographically, and a preview page of a million-row file is an indexed <c>LIMIT</c> rather
/// than a re-parse of the original upload.
/// </para>
/// </remarks>
public sealed class SqliteDatasetSandbox : IDatasetSandboxWriter, IDatasetSandboxReader
{
    /// <summary>The only table a generated query may reference.</summary>
    public const string TableName = "dataset";

    private const string SandboxFileName = "sandbox.sqlite";
    private const string ColumnMetadataTable = "_column_metadata";
    private const string DatasetMetadataTable = "_dataset_metadata";
    private const int InsertBatchSize = 2_000;
    private const int MaxIndexedColumns = 8;

    private readonly IFileStorage _storage;
    private readonly QuerySafetyOptions _options;
    private readonly ILogger<SqliteDatasetSandbox> _logger;

    public SqliteDatasetSandbox(
        IFileStorage storage,
        IOptions<QuerySafetyOptions> options,
        ILogger<SqliteDatasetSandbox> logger)
    {
        _storage = storage;
        _options = options.Value;
        _logger = logger;
    }

    public async Task MaterialiseAsync(
        Guid datasetId,
        TabularData data,
        IReadOnlyList<ColumnProfile> columns,
        CancellationToken cancellationToken = default)
    {
        var path = _storage.GetAbsolutePath(datasetId, SandboxFileName);
        var stopwatch = Stopwatch.StartNew();

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Re-processing replaces the sandbox outright. Dropping tables would leave the file at its
        // previous size, and a half-migrated sandbox is worse than a new one.
        DeleteSandboxFile(path);

        await using var connection = new SqliteConnection(BuildWriteConnectionString(path));
        await connection.OpenAsync(cancellationToken);

        await ExecuteNonQueryAsync(connection, BuildCreateTableSql(columns), cancellationToken);
        await ExecuteNonQueryAsync(connection, BuildMetadataTablesSql(), cancellationToken);

        await InsertRowsAsync(connection, data, columns, cancellationToken);
        await WriteMetadataAsync(connection, data, columns, cancellationToken);
        await CreateIndexesAsync(connection, columns, cancellationToken);

        stopwatch.Stop();

        _logger.LogInformation(
            "Materialised sandbox for dataset {DatasetId}: {RowCount} rows, {ColumnCount} columns in {ElapsedMs}ms.",
            datasetId,
            data.RowCount,
            columns.Count,
            stopwatch.ElapsedMilliseconds);
    }

    public Task DeleteAsync(Guid datasetId, CancellationToken cancellationToken = default)
    {
        DeleteSandboxFile(_storage.GetAbsolutePath(datasetId, SandboxFileName));

        return Task.CompletedTask;
    }

    public Task<bool> ExistsAsync(Guid datasetId, CancellationToken cancellationToken = default) =>
        Task.FromResult(File.Exists(_storage.GetAbsolutePath(datasetId, SandboxFileName)));

    /// <summary>
    /// Reads the schema from the sandbox itself.
    /// </summary>
    /// <remarks>
    /// The column metadata is stored inside the sandbox rather than read back from PostgreSQL, so
    /// the query path has exactly one dependency. A query cannot be built against a schema that
    /// disagrees with the table it is about to run on.
    /// </remarks>
    public async Task<DatasetSchema> GetSchemaAsync(Guid datasetId, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenReadOnlyAsync(datasetId, cancellationToken);

        var columns = new List<SchemaColumn>();

        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                $"SELECT name, sql_name, sql_type, data_type, role, non_missing_count, sample_values " +
                $"FROM {ColumnMetadataTable} ORDER BY ordinal";

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                columns.Add(new SchemaColumn
                {
                    Name = reader.GetString(0),
                    SqlName = reader.GetString(1),
                    SqlType = reader.GetString(2),
                    DataType = Enum.TryParse<ColumnDataType>(reader.GetString(3), out var dataType)
                        ? dataType
                        : ColumnDataType.Text,
                    Role = Enum.TryParse<ColumnRole>(reader.GetString(4), out var role)
                        ? role
                        : ColumnRole.FreeText,
                    NonMissingCount = reader.GetInt32(5),
                    SampleValues = DeserialiseSamples(reader.IsDBNull(6) ? null : reader.GetString(6))
                });
            }
        }

        var rowCount = await ReadRowCountAsync(connection, cancellationToken);

        return new DatasetSchema(TableName, columns, rowCount);
    }

    public async Task<QueryResult> ExecuteQueryAsync(
        Guid datasetId,
        string sql,
        IReadOnlyDictionary<string, object?>? parameters = null,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenReadOnlyAsync(datasetId, cancellationToken);

        return await ExecuteAsync(connection, sql, parameters, cancellationToken);
    }

    public async Task<QueryResult> GetPreviewAsync(
        Guid datasetId,
        PreviewRequest request,
        CancellationToken cancellationToken = default)
    {
        var schema = await GetSchemaAsync(datasetId, cancellationToken);
        var parameters = new Dictionary<string, object?>();
        var builder = new StringBuilder($"SELECT * FROM {SqlIdentifier.Quote(TableName)}");

        builder.Append(BuildSearchClause(schema, request.Search, parameters));
        builder.Append(BuildFilterClauses(schema, request.Filters, parameters, appendToExistingWhere: request.Search is not null));

        // An unrecognised sort column is ignored rather than rejected: the client may be holding a
        // stale column list, and a preview that renders unsorted beats one that errors.
        var sortColumn = request.SortColumn is null ? null : schema.FindColumn(request.SortColumn);

        if (sortColumn is not null)
        {
            builder.Append("\nORDER BY ")
                   .Append(SqlIdentifier.Quote(sortColumn.SqlName))
                   .Append(request.SortDescending ? " DESC" : " ASC");
        }

        var pageSize = Math.Clamp(request.PageSize, 1, _options.MaxRows);
        var offset = Math.Max(0, request.Page - 1) * pageSize;

        builder.Append("\nLIMIT ").Append(pageSize.ToString(CultureInfo.InvariantCulture));
        builder.Append(" OFFSET ").Append(offset.ToString(CultureInfo.InvariantCulture));

        await using var connection = await OpenReadOnlyAsync(datasetId, cancellationToken);

        return await ExecuteAsync(connection, builder.ToString(), parameters, cancellationToken);
    }

    public async Task<int> CountRowsAsync(
        Guid datasetId,
        string? searchTerm = null,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenReadOnlyAsync(datasetId, cancellationToken);

        if (string.IsNullOrWhiteSpace(searchTerm))
        {
            return await ReadRowCountAsync(connection, cancellationToken);
        }

        var schema = await GetSchemaAsync(datasetId, cancellationToken);
        var parameters = new Dictionary<string, object?>();
        var where = BuildSearchClause(schema, searchTerm, parameters);

        var result = await ExecuteAsync(
            connection,
            $"SELECT COUNT(*) FROM {SqlIdentifier.Quote(TableName)}{where}",
            parameters,
            cancellationToken);

        return Convert.ToInt32(result.Rows[0][0], CultureInfo.InvariantCulture);
    }

    public async Task<IReadOnlyList<(double X, double Y)>> SamplePairsAsync(
        Guid datasetId,
        string xColumn,
        string yColumn,
        int maxPoints,
        CancellationToken cancellationToken = default)
    {
        var schema = await GetSchemaAsync(datasetId, cancellationToken);

        var x = schema.FindColumn(xColumn);
        var y = schema.FindColumn(yColumn);

        if (x is null || y is null)
        {
            return Array.Empty<(double, double)>();
        }

        var quotedX = SqlIdentifier.Quote(x.SqlName);
        var quotedY = SqlIdentifier.Quote(y.SqlName);

        // ORDER BY RANDOM() would scan and sort the whole table. Sampling by rowid modulus is a
        // single scan and produces an evenly spread sample, which is all a scatter plot needs.
        var totalRows = Math.Max(1, schema.RowCount);
        var stride = Math.Max(1, totalRows / Math.Max(1, maxPoints));

        var sql =
            $"SELECT {quotedX}, {quotedY} FROM {SqlIdentifier.Quote(TableName)} " +
            $"WHERE {quotedX} IS NOT NULL AND {quotedY} IS NOT NULL AND (rowid % @stride) = 0 " +
            $"LIMIT @limit";

        var parameters = new Dictionary<string, object?> { ["@stride"] = stride, ["@limit"] = maxPoints };

        await using var connection = await OpenReadOnlyAsync(datasetId, cancellationToken);

        var result = await ExecuteAsync(connection, sql, parameters, cancellationToken, maxRows: maxPoints);

        var points = new List<(double, double)>(result.RowCount);

        foreach (var row in result.Rows)
        {
            if (TryConvertToDouble(row[0], out var xValue) && TryConvertToDouble(row[1], out var yValue))
            {
                points.Add((xValue, yValue));
            }
        }

        return points;
    }

    private async Task<QueryResult> ExecuteAsync(
        SqliteConnection connection,
        string sql,
        IReadOnlyDictionary<string, object?>? parameters,
        CancellationToken cancellationToken,
        int? maxRows = null)
    {
        var rowCap = maxRows ?? _options.MaxRows;
        var stopwatch = Stopwatch.StartNew();

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        // The time limit is the last line of defence against a valid but pathological query, such
        // as a triple self-join that passes every syntactic rule and produces billions of rows.
        using var timeLimit = EnforceTimeLimit(connection, cancellationToken);

        if (parameters is not null)
        {
            foreach (var (key, value) in parameters)
            {
                command.Parameters.AddWithValue(key, value ?? DBNull.Value);
            }
        }

        try
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            var columns = ReadColumns(reader);
            var rows = new List<IReadOnlyList<object?>>();
            var truncated = false;

            while (await reader.ReadAsync(cancellationToken))
            {
                // One row past the cap tells us the result was cut short without reading the rest.
                if (rows.Count >= rowCap)
                {
                    truncated = true;
                    break;
                }

                var values = new object?[reader.FieldCount];

                for (var i = 0; i < reader.FieldCount; i++)
                {
                    values[i] = reader.IsDBNull(i) ? null : NormaliseValue(reader.GetValue(i));
                }

                rows.Add(values);
            }

            stopwatch.Stop();

            return new QueryResult
            {
                Columns = columns,
                Rows = rows,
                Truncated = truncated,
                DurationMs = stopwatch.ElapsedMilliseconds,
                Sql = sql
            };
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteInterruptCode && timeLimit.Expired)
        {
            stopwatch.Stop();

            _logger.LogWarning(
                "Sandbox query interrupted at the {TimeoutSeconds}s time limit.",
                _options.TimeoutSeconds);

            throw new QueryExecutionException(
                $"The query exceeded the {_options.TimeoutSeconds}-second time limit and was stopped. Narrow it " +
                "with a WHERE clause or aggregate before joining.",
                ex);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteInterruptCode)
        {
            // Interrupted because the caller went away, not because of the limit.
            throw new OperationCanceledException("The query was cancelled.", ex, cancellationToken);
        }
        catch (SqliteException ex)
        {
            stopwatch.Stop();

            _logger.LogWarning(ex, "Sandbox query failed after {ElapsedMs}ms.", stopwatch.ElapsedMilliseconds);

            // The message names a column or syntax position and is genuinely useful to the user, so
            // it is passed through — but as a domain exception, not a raw provider error.
            throw new QueryExecutionException($"The query could not be executed: {ex.Message}", ex);
        }
    }

    /// <summary>SQLite's result code for a statement stopped by <c>sqlite3_interrupt</c>.</summary>
    private const int SqliteInterruptCode = 9;

    /// <summary>
    /// Arms a timer that interrupts whatever statement the connection is running.
    /// </summary>
    /// <remarks>
    /// <c>SqliteCommand.CommandTimeout</c> does not do this: in Microsoft.Data.Sqlite it bounds how
    /// long a command waits for a lock, not how long it may run. A query that is merely expensive
    /// runs to completion under it, however long that takes. <c>sqlite3_interrupt</c> is SQLite's
    /// supported way to stop a running statement from another thread; the statement then fails with
    /// <c>SQLITE_INTERRUPT</c>, which the caller turns into a readable error.
    /// </remarks>
    private QueryTimeLimit EnforceTimeLimit(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        source.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));

        var handle = connection.Handle;
        var registration = source.Token.Register(() =>
        {
            if (handle is not null)
            {
                SQLitePCL.raw.sqlite3_interrupt(handle);
            }
        });

        return new QueryTimeLimit(source, registration, cancellationToken);
    }

    /// <summary>Owns the timer for one query and reports whether it was the timer that fired.</summary>
    private sealed class QueryTimeLimit : IDisposable
    {
        private readonly CancellationTokenSource _source;
        private readonly CancellationTokenRegistration _registration;
        private readonly CancellationToken _callerToken;

        public QueryTimeLimit(
            CancellationTokenSource source,
            CancellationTokenRegistration registration,
            CancellationToken callerToken)
        {
            _source = source;
            _registration = registration;
            _callerToken = callerToken;
        }

        /// <summary>True when the limit elapsed, as opposed to the caller cancelling.</summary>
        public bool Expired => _source.IsCancellationRequested && !_callerToken.IsCancellationRequested;

        public void Dispose()
        {
            // Unregister first, so the interrupt cannot fire against the next statement on this
            // connection after this one has finished.
            _registration.Dispose();
            _source.Dispose();
        }
    }

    private async Task InsertRowsAsync(
        SqliteConnection connection,
        TabularData data,
        IReadOnlyList<ColumnProfile> columns,
        CancellationToken cancellationToken)
    {
        if (data.RowCount == 0)
        {
            return;
        }

        var columnList = string.Join(", ", columns.Select(c => SqlIdentifier.Quote(c.SqlName)));
        var placeholders = string.Join(", ", columns.Select((_, i) => $"@p{i}"));
        var insertSql = $"INSERT INTO {SqlIdentifier.Quote(TableName)} ({columnList}) VALUES ({placeholders})";

        // One transaction per batch with a single prepared command. Inserting row by row with
        // autocommit is roughly two orders of magnitude slower — SQLite fsyncs on every commit.
        var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = insertSql;
            command.Transaction = transaction;

            var parameters = new SqliteParameter[columns.Count];

            for (var i = 0; i < columns.Count; i++)
            {
                parameters[i] = command.CreateParameter();
                parameters[i].ParameterName = $"@p{i}";
                command.Parameters.Add(parameters[i]);
            }

            var rowsInBatch = 0;

            for (var rowIndex = 0; rowIndex < data.RowCount; rowIndex++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var row = data.Rows[rowIndex];

                for (var i = 0; i < columns.Count; i++)
                {
                    var raw = i < row.Length ? row[i] : null;
                    parameters[i].Value = ConvertForStorage(raw, columns[i]) ?? DBNull.Value;
                }

                await command.ExecuteNonQueryAsync(cancellationToken);

                if (++rowsInBatch < InsertBatchSize)
                {
                    continue;
                }

                await transaction.CommitAsync(cancellationToken);
                await transaction.DisposeAsync();

                transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
                command.Transaction = transaction;
                rowsInBatch = 0;
            }

            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            await transaction.DisposeAsync();
        }
    }

    /// <summary>
    /// Converts a raw cell to the storage type implied by the column's inferred type.
    /// </summary>
    /// <remarks>
    /// This conversion is what makes the sandbox useful rather than just convenient. Stored as text,
    /// <c>ORDER BY revenue DESC</c> puts 9 above 1000 and <c>AVG</c> returns zero. Values that fail
    /// to parse are stored as NULL — the profile already reported them as unparseable, and a numeric
    /// column containing the string "unknown" would defeat the typing for every other row.
    /// </remarks>
    private static object? ConvertForStorage(string? raw, ColumnProfile column)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var value = raw.Trim();

        switch (column.DataType)
        {
            case ColumnDataType.Integer:
                return ValueParser.TryParseNumber(value, out var integral)
                    ? Math.Abs(integral) <= long.MaxValue ? (long)integral : integral
                    : null;

            case ColumnDataType.Decimal:
                return ValueParser.TryParseNumber(value, out var number) ? number : null;

            case ColumnDataType.DateTime:
                // ISO-8601 text sorts and compares chronologically, and strftime understands it.
                return ValueParser.TryParseDate(value, out var date)
                    ? date.TimeOfDay == TimeSpan.Zero
                        ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                        : date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                    : null;

            case ColumnDataType.Boolean:
                return ValueParser.TryParseBoolean(value, out var flag) ? flag ? "true" : "false" : null;

            default:
                return value;
        }
    }

    private static string BuildCreateTableSql(IReadOnlyList<ColumnProfile> columns)
    {
        var definitions = columns.Select(c =>
            $"  {SqlIdentifier.Quote(c.SqlName)} {MapSqlType(c.DataType)}");

        return $"CREATE TABLE {SqlIdentifier.Quote(TableName)} (\n{string.Join(",\n", definitions)}\n);";
    }

    private static string MapSqlType(ColumnDataType dataType) => dataType switch
    {
        ColumnDataType.Integer => "INTEGER",
        ColumnDataType.Decimal => "REAL",
        _ => "TEXT"
    };

    private static string BuildMetadataTablesSql() =>
        $"""
         CREATE TABLE {ColumnMetadataTable} (
           ordinal INTEGER PRIMARY KEY,
           name TEXT NOT NULL,
           sql_name TEXT NOT NULL,
           sql_type TEXT NOT NULL,
           data_type TEXT NOT NULL,
           role TEXT NOT NULL,
           non_missing_count INTEGER NOT NULL,
           sample_values TEXT
         );
         CREATE TABLE {DatasetMetadataTable} (
           key TEXT PRIMARY KEY,
           value TEXT NOT NULL
         );
         """;

    private async Task WriteMetadataAsync(
        SqliteConnection connection,
        TabularData data,
        IReadOnlyList<ColumnProfile> columns,
        CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await using (var command = connection.CreateCommand())
        {
            command.Transaction = (SqliteTransaction)transaction;
            command.CommandText =
                $"INSERT INTO {ColumnMetadataTable} " +
                "(ordinal, name, sql_name, sql_type, data_type, role, non_missing_count, sample_values) " +
                "VALUES (@ordinal, @name, @sqlName, @sqlType, @dataType, @role, @nonMissing, @samples)";

            foreach (var column in columns)
            {
                command.Parameters.Clear();
                command.Parameters.AddWithValue("@ordinal", column.OrdinalPosition);
                command.Parameters.AddWithValue("@name", column.Name);
                command.Parameters.AddWithValue("@sqlName", column.SqlName);
                command.Parameters.AddWithValue("@sqlType", MapSqlType(column.DataType));
                command.Parameters.AddWithValue("@dataType", column.DataType.ToString());
                command.Parameters.AddWithValue("@role", column.Role.ToString());
                command.Parameters.AddWithValue("@nonMissing", column.TotalCount - column.MissingCount);
                command.Parameters.AddWithValue("@samples", JsonSerializer.Serialize(column.SampleValues));

                await command.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        await using (var command = connection.CreateCommand())
        {
            command.Transaction = (SqliteTransaction)transaction;
            command.CommandText =
                $"INSERT INTO {DatasetMetadataTable} (key, value) VALUES ('row_count', @rowCount)";
            command.Parameters.AddWithValue("@rowCount", data.RowCount.ToString(CultureInfo.InvariantCulture));

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Indexes the columns most likely to be grouped or filtered on.
    /// </summary>
    /// <remarks>
    /// Bounded deliberately: every index costs write time during materialisation and file size
    /// afterwards. Categorical and date columns are what <c>GROUP BY</c> and <c>WHERE</c> clauses
    /// actually reference, and high-cardinality text columns would gain little for their cost.
    /// </remarks>
    private async Task CreateIndexesAsync(
        SqliteConnection connection,
        IReadOnlyList<ColumnProfile> columns,
        CancellationToken cancellationToken)
    {
        var indexable = columns
            .Where(c => c.Role is ColumnRole.Categorical or ColumnRole.Temporal or ColumnRole.Boolean)
            .Where(c => c.UniqueCount > 1)
            .OrderBy(c => c.UniqueCount)
            .Take(MaxIndexedColumns);

        foreach (var column in indexable)
        {
            var sql =
                $"CREATE INDEX {SqlIdentifier.Quote($"ix_{column.SqlName}")} " +
                $"ON {SqlIdentifier.Quote(TableName)} ({SqlIdentifier.Quote(column.SqlName)});";

            await ExecuteNonQueryAsync(connection, sql, cancellationToken);
        }
    }

    /// <summary>
    /// Builds a case-insensitive search across text-bearing columns.
    /// </summary>
    /// <remarks>
    /// The term is bound as a parameter and its LIKE wildcards are escaped, so searching for a
    /// literal <c>%</c> finds a percent sign rather than matching every row.
    /// </remarks>
    private static string BuildSearchClause(
        DatasetSchema schema,
        string? searchTerm,
        Dictionary<string, object?> parameters)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
        {
            return string.Empty;
        }

        var searchable = schema.Columns
            .Where(c => c.Role is not ColumnRole.Empty)
            .ToArray();

        if (searchable.Length == 0)
        {
            return string.Empty;
        }

        var parameterName = $"@search{parameters.Count}";

        parameters[parameterName] = $"%{EscapeLike(searchTerm.Trim())}%";

        var clauses = searchable.Select(c =>
            $"CAST({SqlIdentifier.Quote(c.SqlName)} AS TEXT) LIKE {parameterName} ESCAPE '\\'");

        return "\nWHERE (" + string.Join(" OR ", clauses) + ")";
    }

    private static string BuildFilterClauses(
        DatasetSchema schema,
        IReadOnlyDictionary<string, string>? filters,
        Dictionary<string, object?> parameters,
        bool appendToExistingWhere)
    {
        if (filters is null || filters.Count == 0)
        {
            return string.Empty;
        }

        var clauses = new List<string>(filters.Count);

        foreach (var (columnName, value) in filters)
        {
            var column = schema.FindColumn(columnName);

            if (column is null)
            {
                continue;
            }

            var parameterName = $"@f{parameters.Count}";
            parameters[parameterName] = value;
            clauses.Add($"{SqlIdentifier.Quote(column.SqlName)} = {parameterName}");
        }

        if (clauses.Count == 0)
        {
            return string.Empty;
        }

        var joined = string.Join(" AND ", clauses);

        return appendToExistingWhere ? $"\n  AND {joined}" : $"\nWHERE {joined}";
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
             .Replace("%", "\\%", StringComparison.Ordinal)
             .Replace("_", "\\_", StringComparison.Ordinal);

    /// <summary>
    /// Opens a connection that cannot write, by two independent mechanisms.
    /// </summary>
    /// <remarks>
    /// <c>Mode=ReadOnly</c> opens the file without write permission; <c>PRAGMA query_only</c> makes
    /// the connection refuse write statements. Either alone would be enough. Both are set because
    /// this is the connection that executes model-generated SQL, and a connection-string typo
    /// should not be the only thing standing between a generated query and a writable database.
    /// </remarks>
    private async Task<SqliteConnection> OpenReadOnlyAsync(Guid datasetId, CancellationToken cancellationToken)
    {
        var path = _storage.GetAbsolutePath(datasetId, SandboxFileName);

        if (!File.Exists(path))
        {
            throw new DatasetProcessingException(
                "This dataset has not been prepared for querying yet. If processing has finished, re-upload the " +
                "file to rebuild it.");
        }

        var connection = new SqliteConnection(BuildReadOnlyConnectionString(path));

        try
        {
            await connection.OpenAsync(cancellationToken);
            await ExecuteNonQueryAsync(connection, "PRAGMA query_only = ON;", cancellationToken);

            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static string BuildWriteConnectionString(string path) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Private,
            Pooling = false
        }.ToString();

    private static string BuildReadOnlyConnectionString(string path) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            Cache = SqliteCacheMode.Private,
            Pooling = false
        }.ToString();

    private static async Task ExecuteNonQueryAsync(
        SqliteConnection connection,
        string sql,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<int> ReadRowCountAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT value FROM {DatasetMetadataTable} WHERE key = 'row_count'";

        var value = await command.ExecuteScalarAsync(cancellationToken);

        return value is string text
               && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var rowCount)
            ? rowCount
            : 0;
    }

    private static IReadOnlyList<QueryColumn> ReadColumns(IDataRecord reader)
    {
        var columns = new QueryColumn[reader.FieldCount];

        for (var i = 0; i < reader.FieldCount; i++)
        {
            columns[i] = new QueryColumn
            {
                Name = reader.GetName(i),
                DataType = reader.GetDataTypeName(i)
            };
        }

        return columns;
    }

    /// <summary>
    /// Converts a provider value to something that serialises predictably as JSON.
    /// </summary>
    private static object? NormaliseValue(object value) => value switch
    {
        DBNull => null,
        byte[] bytes => Convert.ToBase64String(bytes),
        DateTime dateTime => dateTime.ToString("O", CultureInfo.InvariantCulture),
        _ => value
    };

    private static bool TryConvertToDouble(object? raw, out double value)
    {
        value = 0;

        switch (raw)
        {
            case double d:
                value = d;
                return true;
            case long l:
                value = l;
                return true;
            case string s when ValueParser.TryParseNumber(s, out var parsed):
                value = parsed;
                return true;
            default:
                return false;
        }
    }

    private static IReadOnlyList<string> DeserialiseSamples(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Array.Empty<string>();
        }

        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? Array.Empty<string>();
        }
        catch (JsonException)
        {
            return Array.Empty<string>();
        }
    }

    private void DeleteSandboxFile(string path)
    {
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            // Pooling is disabled on both connection strings, but the native handle can outlive the
            // managed object briefly; clearing the pool makes the delete deterministic.
            SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Could not delete the sandbox file at {Path}.", path);
        }
    }
}
