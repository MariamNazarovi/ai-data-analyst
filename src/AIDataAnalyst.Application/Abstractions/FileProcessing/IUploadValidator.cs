using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.Abstractions.FileProcessing;

/// <summary>
/// Validates an upload before a single byte is written to disk.
/// </summary>
/// <remarks>
/// Extension checks alone are not enough — a renamed executable is still an executable — so
/// implementations also inspect the leading bytes to confirm the content matches the declared
/// format, and sanitise the file name to a safe form.
/// </remarks>
public interface IUploadValidator
{
    /// <exception cref="Domain.Exceptions.FileValidationException">The upload is rejected.</exception>
    Task<UploadValidationResult> ValidateAsync(
        string fileName,
        long sizeBytes,
        Stream content,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reduces a client-supplied file name to a safe one: directory components removed, unsafe
    /// characters replaced, length capped, extension preserved.
    /// </summary>
    string SanitiseFileName(string fileName);
}

public sealed record UploadValidationResult(DatasetFileType FileType, string SanitisedFileName);
