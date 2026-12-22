using System.Globalization;
using System.Text;
using AIDataAnalyst.Application.Abstractions.FileProcessing;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Models.Tabular;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.Domain.Exceptions;
using CsvHelper;
using CsvHelper.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Infrastructure.FileProcessing;

/// <summary>
/// Reads CSV files, detecting the delimiter and tolerating the irregularities real exports contain.
/// </summary>
/// <remarks>
/// <para>
/// Configured to be forgiving rather than strict. Ragged rows, missing fields and stray quotes are
/// common in files people export from other systems, and refusing the whole upload over one bad row
/// is worse than reading it and reporting the problem as a data-quality issue. What is not tolerated
/// is a file with no header row, because every downstream feature is built on named columns.
/// </para>
/// <para>
/// The delimiter is detected rather than assumed: semicolon-delimited CSV is the default export
/// format across much of Europe, and reading it as comma-delimited yields one enormous column.
/// </para>
/// </remarks>
public sealed class CsvFileReader : ITabularFileReader
{
    private static readonly string[] CandidateDelimiters = { ",", ";", "\t", "|" };

    private readonly DataProcessingOptions _options;
    private readonly ILogger<CsvFileReader> _logger;

    public CsvFileReader(IOptions<DataProcessingOptions> options, ILogger<CsvFileReader> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public DatasetFileType FileType => DatasetFileType.Csv;

    public async Task<TabularData> ReadAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        var delimiter = await DetectDelimiterAsync(stream, cancellationToken);

        var configuration = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            Delimiter = delimiter,
            HasHeaderRecord = true,
            DetectColumnCountChanges = false,
            MissingFieldFound = null,
            BadDataFound = null,
            TrimOptions = TrimOptions.Trim,
            IgnoreBlankLines = true,
            AllowComments = false
        };

        // detectEncodingFromByteOrderMarks handles the UTF-8 BOM that Excel writes, which would
        // otherwise become part of the first column's name.
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        using var csv = new CsvReader(reader, configuration);

        try
        {
            if (!await csv.ReadAsync())
            {
                throw new DatasetProcessingException("The CSV file is empty.");
            }

            csv.ReadHeader();

            var headers = BuildHeaders(csv.HeaderRecord);

            if (headers.Count == 0)
            {
                throw new DatasetProcessingException(
                    "No header row was found. The first row of the file must name each column.");
            }

            var rows = new List<string?[]>();
            var truncated = false;

            while (await csv.ReadAsync())
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (rows.Count >= _options.MaxRows)
                {
                    truncated = true;
                    break;
                }

                rows.Add(ReadRow(csv, headers.Count));
            }

            _logger.LogDebug(
                "Read {RowCount} rows and {ColumnCount} columns from CSV using delimiter '{Delimiter}'.",
                rows.Count,
                headers.Count,
                delimiter);

            return new TabularData(headers, rows, truncated);
        }
        catch (DomainException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new DatasetProcessingException(
                "The CSV file could not be read. Check that it is valid text with a header row and consistent " +
                "quoting.",
                ex);
        }
    }

    private string?[] ReadRow(CsvReader csv, int columnCount)
    {
        var row = new string?[columnCount];
        var available = csv.Parser.Count;

        for (var i = 0; i < columnCount; i++)
        {
            // Short rows are filled with nulls rather than rejected; the profiler reports them as
            // missing values, which is what they are.
            if (i >= available)
            {
                row[i] = null;
                continue;
            }

            var value = csv.Parser[i];
            row[i] = string.IsNullOrWhiteSpace(value) ? null : value;
        }

        return row;
    }

    /// <summary>
    /// Names the columns, replacing blanks and truncating to the configured column limit.
    /// </summary>
    private IReadOnlyList<string> BuildHeaders(string[]? headerRecord)
    {
        if (headerRecord is null || headerRecord.Length == 0)
        {
            return Array.Empty<string>();
        }

        var take = Math.Min(headerRecord.Length, _options.MaxColumns);
        var headers = new List<string>(take);

        for (var i = 0; i < take; i++)
        {
            var header = headerRecord[i]?.Trim();

            headers.Add(string.IsNullOrWhiteSpace(header)
                ? FormattableString.Invariant($"Column {i + 1}")
                : header);
        }

        if (headerRecord.Length > _options.MaxColumns)
        {
            _logger.LogWarning(
                "CSV has {ActualColumns} columns; only the first {MaxColumns} were read.",
                headerRecord.Length,
                _options.MaxColumns);
        }

        return headers;
    }

    /// <summary>
    /// Detects the delimiter by counting candidates in the header line.
    /// </summary>
    /// <remarks>
    /// The header is the right line to sample: it rarely contains quoted values with embedded
    /// separators, which is what makes counting unreliable on data rows. Ties fall back to a comma.
    /// </remarks>
    private static async Task<string> DetectDelimiterAsync(Stream stream, CancellationToken cancellationToken)
    {
        var originalPosition = stream.CanSeek ? stream.Position : 0;

        using var reader = new StreamReader(stream, Encoding.UTF8, true, 1024, leaveOpen: true);
        var firstLine = await reader.ReadLineAsync(cancellationToken);

        if (stream.CanSeek)
        {
            stream.Position = originalPosition;
        }

        if (string.IsNullOrEmpty(firstLine))
        {
            return ",";
        }

        var best = ",";
        var bestCount = 0;

        foreach (var candidate in CandidateDelimiters)
        {
            var count = CountOutsideQuotes(firstLine, candidate[0]);

            if (count > bestCount)
            {
                bestCount = count;
                best = candidate;
            }
        }

        return best;
    }

    private static int CountOutsideQuotes(string line, char delimiter)
    {
        var count = 0;
        var inQuotes = false;

        foreach (var c in line)
        {
            if (c == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (c == delimiter && !inQuotes)
            {
                count++;
            }
        }

        return count;
    }
}
