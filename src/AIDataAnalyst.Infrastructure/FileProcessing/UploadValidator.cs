using System.Text;
using AIDataAnalyst.Application.Abstractions.FileProcessing;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.Domain.Exceptions;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Infrastructure.FileProcessing;

/// <summary>
/// Validates an upload before it is written to disk, and reduces its name to a safe one.
/// </summary>
/// <remarks>
/// Three separate checks, because each catches something the others miss. The extension decides how
/// the file will be parsed. The size bounds what will be read into memory. The leading bytes confirm
/// the content matches the extension — a file named <c>.csv</c> containing a ZIP archive is not a
/// CSV, whatever it is called, and an XLSX that is really an executable should never reach the
/// parser.
/// </remarks>
public sealed class UploadValidator : IUploadValidator
{
    /// <summary>XLSX is a ZIP container, so its first two bytes are always <c>PK</c>.</summary>
    private static readonly byte[] ZipSignature = { 0x50, 0x4B };

    /// <summary>Signatures that are never a spreadsheet and must be refused outright.</summary>
    private static readonly (byte[] Signature, string Description)[] ForbiddenSignatures =
    {
        (new byte[] { 0x4D, 0x5A }, "a Windows executable"),
        (new byte[] { 0x7F, 0x45, 0x4C, 0x46 }, "a Linux executable"),
        (new byte[] { 0x25, 0x50, 0x44, 0x46 }, "a PDF"),
        (new byte[] { 0x89, 0x50, 0x4E, 0x47 }, "a PNG image"),
        (new byte[] { 0xFF, 0xD8, 0xFF }, "a JPEG image"),
        (new byte[] { 0x1F, 0x8B }, "a gzip archive"),
        (new byte[] { 0xD0, 0xCF, 0x11, 0xE0 }, "a legacy .xls file, which is not supported")
    };

    private const int MaxFileNameLength = 120;

    private readonly FileUploadOptions _options;

    public UploadValidator(IOptions<FileUploadOptions> options)
    {
        _options = options.Value;
    }

    public async Task<UploadValidationResult> ValidateAsync(
        string fileName,
        long sizeBytes,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new FileValidationException("A file name is required.");
        }

        var extension = Path.GetExtension(fileName).ToLowerInvariant();

        if (!_options.AllowedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            throw new FileValidationException(
                $"'{extension}' files are not supported. Upload one of: {string.Join(", ", _options.AllowedExtensions)}.");
        }

        if (sizeBytes < _options.MinFileSizeBytes)
        {
            throw new FileValidationException(
                "The file is empty or too small to contain a header row and data.");
        }

        if (sizeBytes > _options.MaxFileSizeBytes)
        {
            var limitMb = _options.MaxFileSizeBytes / 1024d / 1024d;

            throw new FileValidationException(
                $"The file is {sizeBytes / 1024d / 1024d:0.#} MB, which exceeds the {limitMb:0.#} MB limit.");
        }

        var fileType = extension switch
        {
            ".csv" => DatasetFileType.Csv,
            ".xlsx" => DatasetFileType.Xlsx,
            _ => throw new FileValidationException($"'{extension}' files are not supported.")
        };

        await ValidateContentAsync(content, fileType, cancellationToken);

        return new UploadValidationResult(fileType, SanitiseFileName(fileName));
    }

    /// <summary>
    /// Inspects the leading bytes to confirm the content matches the declared format.
    /// </summary>
    private async Task ValidateContentAsync(
        Stream content,
        DatasetFileType fileType,
        CancellationToken cancellationToken)
    {
        if (!content.CanSeek)
        {
            // The upload path guarantees a seekable stream; if that ever changes, fail loudly rather
            // than skipping the check silently.
            throw new FileValidationException("The upload could not be inspected before being stored.");
        }

        var originalPosition = content.Position;
        content.Position = 0;

        var header = new byte[512];
        var read = await content.ReadAsync(header.AsMemory(0, header.Length), cancellationToken);

        content.Position = originalPosition;

        if (read == 0)
        {
            throw new FileValidationException("The file is empty.");
        }

        foreach (var (signature, description) in ForbiddenSignatures)
        {
            if (!StartsWith(header, read, signature))
            {
                continue;
            }

            // XLSX is a ZIP, and gzip is not, so this only fires for genuinely wrong content.
            throw new FileValidationException(
                $"The file content looks like {description}, not a {DescribeFormat(fileType)} file.");
        }

        switch (fileType)
        {
            case DatasetFileType.Xlsx when !StartsWith(header, read, ZipSignature):
                throw new FileValidationException(
                    "This does not look like a valid .xlsx file. Excel workbooks are ZIP containers and should " +
                    "begin with a PK signature. If you exported from an older version of Excel, save as .xlsx " +
                    "or export to CSV.");

            case DatasetFileType.Csv when StartsWith(header, read, ZipSignature):
                throw new FileValidationException(
                    "This file is named .csv but its content is a ZIP archive. If it is an Excel workbook, rename " +
                    "it to .xlsx and upload it again.");

            case DatasetFileType.Csv when ContainsNullBytes(header, read):
                // Text files do not contain null bytes; binary content renamed to .csv does.
                throw new FileValidationException(
                    "This file is named .csv but contains binary data. Export it as plain text and try again.");
        }
    }

    /// <summary>
    /// Reduces a client-supplied name to a safe one: no directory components, no unsafe characters,
    /// bounded length, extension preserved.
    /// </summary>
    /// <remarks>
    /// The name is only ever used as the final segment of a path, and the storage layer verifies the
    /// resolved path independently. This is the first of those two defences, not the only one.
    /// </remarks>
    public string SanitiseFileName(string fileName)
    {
        // GetFileName strips directory components, which removes ../ and absolute paths outright.
        // On Linux it does not treat a backslash as a separator, so Windows-style paths are normalised first.
        var name = Path.GetFileName(fileName.Trim().Replace('\\', '/'));

        if (string.IsNullOrWhiteSpace(name))
        {
            return $"upload-{DateTime.UtcNow:yyyyMMddHHmmss}.csv";
        }

        var extension = Path.GetExtension(name).ToLowerInvariant();
        var stem = Path.GetFileNameWithoutExtension(name);
        var builder = new StringBuilder(stem.Length);
        var lastWasSeparator = false;

        foreach (var c in stem)
        {
            if (char.IsLetterOrDigit(c) && c < 128)
            {
                builder.Append(c);
                lastWasSeparator = false;
            }
            else if (!lastWasSeparator && builder.Length > 0)
            {
                builder.Append('-');
                lastWasSeparator = true;
            }
        }

        var safeStem = builder.ToString().Trim('-');

        if (safeStem.Length == 0)
        {
            safeStem = "dataset";
        }

        if (safeStem.Length > MaxFileNameLength)
        {
            safeStem = safeStem[..MaxFileNameLength].TrimEnd('-');
        }

        return safeStem + extension;
    }

    private static bool StartsWith(byte[] buffer, int length, byte[] signature)
    {
        if (length < signature.Length)
        {
            return false;
        }

        for (var i = 0; i < signature.Length; i++)
        {
            if (buffer[i] != signature[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Looks for null bytes, skipping a UTF-16 byte-order mark — UTF-16 text is legitimately full
    /// of nulls and is a perfectly valid CSV encoding.
    /// </summary>
    private static bool ContainsNullBytes(byte[] buffer, int length)
    {
        var isUtf16 = length >= 2
                      && (buffer[0] == 0xFF && buffer[1] == 0xFE || buffer[0] == 0xFE && buffer[1] == 0xFF);

        if (isUtf16)
        {
            return false;
        }

        for (var i = 0; i < length; i++)
        {
            if (buffer[i] == 0)
            {
                return true;
            }
        }

        return false;
    }

    private static string DescribeFormat(DatasetFileType fileType) =>
        fileType == DatasetFileType.Csv ? "CSV" : "Excel";
}
