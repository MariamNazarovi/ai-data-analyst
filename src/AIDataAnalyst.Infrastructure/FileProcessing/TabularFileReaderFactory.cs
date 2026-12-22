using AIDataAnalyst.Application.Abstractions.FileProcessing;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.Domain.Exceptions;

namespace AIDataAnalyst.Infrastructure.FileProcessing;

/// <summary>
/// Resolves the reader for a file type from the registered readers.
/// </summary>
/// <remarks>
/// Built from the injected collection rather than a switch statement, so supporting a new format is
/// a matter of writing an <see cref="ITabularFileReader"/> and registering it — this class does not
/// change, and neither does anything that calls it.
/// </remarks>
public sealed class TabularFileReaderFactory : ITabularFileReaderFactory
{
    private readonly IReadOnlyDictionary<DatasetFileType, ITabularFileReader> _readers;

    public TabularFileReaderFactory(IEnumerable<ITabularFileReader> readers)
    {
        _readers = readers.ToDictionary(r => r.FileType);
    }

    public ITabularFileReader GetReader(DatasetFileType fileType)
    {
        if (_readers.TryGetValue(fileType, out var reader))
        {
            return reader;
        }

        throw new FileValidationException($"No reader is available for {fileType} files.");
    }
}
