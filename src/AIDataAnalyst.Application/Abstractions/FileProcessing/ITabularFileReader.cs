using AIDataAnalyst.Application.Models.Tabular;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.Abstractions.FileProcessing;

/// <summary>Reads one upload format into the common <see cref="TabularData"/> shape.</summary>
public interface ITabularFileReader
{
    DatasetFileType FileType { get; }

    /// <summary>
    /// Reads headers and rows from a stream. Implementations must not read more than the configured
    /// row and column limits into memory, and must throw
    /// <see cref="Domain.Exceptions.DatasetProcessingException"/> for malformed input.
    /// </summary>
    Task<TabularData> ReadAsync(Stream stream, CancellationToken cancellationToken = default);
}

/// <summary>Resolves the reader for a file type.</summary>
public interface ITabularFileReaderFactory
{
    /// <exception cref="Domain.Exceptions.FileValidationException">The format is not supported.</exception>
    ITabularFileReader GetReader(DatasetFileType fileType);
}
