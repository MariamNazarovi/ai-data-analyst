using System.Globalization;
using AIDataAnalyst.Application.Abstractions.FileProcessing;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Models.Tabular;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.Domain.Exceptions;
using ClosedXML.Excel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Infrastructure.FileProcessing;

/// <summary>
/// Reads the first worksheet of an .xlsx workbook.
/// </summary>
/// <remarks>
/// <para>
/// Two things make Excel harder than CSV. Dates are stored as serial numbers with a display format,
/// so a cell that reads <c>2024-03-15</c> is really <c>45366</c> — reading the raw value gives a
/// number, and reading the formatted string gives whatever locale the author's machine used. Dates
/// are therefore normalised to ISO-8601 here, where the type is still known, rather than left for
/// the parser to guess at later.
/// </para>
/// <para>
/// The other is that a worksheet's used range can extend far past the data, because a cell was
/// formatted once and cleared. Trailing empty rows and columns are trimmed rather than imported as
/// thousands of missing values.
/// </para>
/// </remarks>
public sealed class ExcelFileReader : ITabularFileReader
{
    private readonly DataProcessingOptions _options;
    private readonly ILogger<ExcelFileReader> _logger;

    public ExcelFileReader(IOptions<DataProcessingOptions> options, ILogger<ExcelFileReader> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public DatasetFileType FileType => DatasetFileType.Xlsx;

    public Task<TabularData> ReadAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        try
        {
            using var workbook = new XLWorkbook(stream);
            var worksheet = workbook.Worksheets.FirstOrDefault()
                            ?? throw new DatasetProcessingException("The workbook contains no worksheets.");

            if (workbook.Worksheets.Count > 1)
            {
                _logger.LogInformation(
                    "Workbook has {SheetCount} sheets; reading only '{SheetName}'.",
                    workbook.Worksheets.Count,
                    worksheet.Name);
            }

            var range = worksheet.RangeUsed();

            if (range is null)
            {
                throw new DatasetProcessingException("The first worksheet is empty.");
            }

            var headers = ReadHeaders(range, out var columnCount);

            if (headers.Count == 0)
            {
                throw new DatasetProcessingException(
                    "No header row was found. The first row of the worksheet must name each column.");
            }

            var rows = ReadRows(range, columnCount, cancellationToken, out var truncated);

            _logger.LogDebug(
                "Read {RowCount} rows and {ColumnCount} columns from worksheet '{SheetName}'.",
                rows.Count,
                headers.Count,
                worksheet.Name);

            return Task.FromResult(new TabularData(headers, rows, truncated));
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
                "The Excel file could not be read. Check that it is a valid .xlsx workbook with a header row in " +
                "the first sheet.",
                ex);
        }
    }

    private IReadOnlyList<string> ReadHeaders(IXLRange range, out int columnCount)
    {
        var headerRow = range.FirstRow();
        var available = Math.Min(headerRow.CellCount(), _options.MaxColumns);
        var headers = new List<string>(available);

        for (var i = 1; i <= available; i++)
        {
            var value = headerRow.Cell(i).GetFormattedString().Trim();

            headers.Add(string.IsNullOrWhiteSpace(value)
                ? FormattableString.Invariant($"Column {i}")
                : value);
        }

        // Trailing headerless columns come from stray formatting, not data.
        while (headers.Count > 0 && headers[^1].StartsWith("Column ", StringComparison.Ordinal)
                                 && IsColumnEmpty(range, headers.Count))
        {
            headers.RemoveAt(headers.Count - 1);
        }

        columnCount = headers.Count;

        return headers;
    }

    private static bool IsColumnEmpty(IXLRange range, int columnIndex)
    {
        var rowCount = Math.Min(range.RowCount(), 50);

        for (var row = 2; row <= rowCount; row++)
        {
            if (!range.Cell(row, columnIndex).IsEmpty())
            {
                return false;
            }
        }

        return true;
    }

    private List<string?[]> ReadRows(
        IXLRange range,
        int columnCount,
        CancellationToken cancellationToken,
        out bool truncated)
    {
        var rows = new List<string?[]>();
        var totalRows = range.RowCount();
        truncated = false;

        for (var rowIndex = 2; rowIndex <= totalRows; rowIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (rows.Count >= _options.MaxRows)
            {
                truncated = true;
                break;
            }

            var values = new string?[columnCount];
            var hasValue = false;

            for (var column = 1; column <= columnCount; column++)
            {
                var value = ReadCell(range.Cell(rowIndex, column));
                values[column - 1] = value;

                if (value is not null)
                {
                    hasValue = true;
                }
            }

            // Entirely blank rows inside the used range are formatting artefacts, not records.
            if (hasValue)
            {
                rows.Add(values);
            }
        }

        return rows;
    }

    /// <summary>
    /// Reads one cell as text, converting dates to ISO-8601 so they are unambiguous downstream.
    /// </summary>
    private static string? ReadCell(IXLCell cell)
    {
        if (cell.IsEmpty())
        {
            return null;
        }

        // A cell holding an error, such as #DIV/0!, has no usable value.
        if (cell.Value.IsError)
        {
            return null;
        }

        if (cell.Value.IsDateTime)
        {
            var dateTime = cell.Value.GetDateTime();

            return dateTime.TimeOfDay == TimeSpan.Zero
                ? dateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : dateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }

        if (cell.Value.IsNumber)
        {
            // The invariant round-trip avoids picking up the author's decimal separator.
            return cell.Value.GetNumber().ToString("G17", CultureInfo.InvariantCulture);
        }

        if (cell.Value.IsBoolean)
        {
            return cell.Value.GetBoolean() ? "true" : "false";
        }

        var text = cell.GetFormattedString().Trim();

        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
