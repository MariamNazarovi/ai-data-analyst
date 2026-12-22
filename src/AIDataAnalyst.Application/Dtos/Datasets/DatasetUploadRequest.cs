namespace AIDataAnalyst.Application.Dtos.Datasets;

/// <summary>
/// An upload, expressed without any reference to ASP.NET types so the application layer stays
/// framework-agnostic and the upload path can be unit tested with a plain memory stream.
/// </summary>
public sealed class DatasetUploadRequest
{
    public required string FileName { get; init; }

    public required long SizeBytes { get; init; }

    /// <summary>The upload stream. Owned by the caller; the service reads it but does not dispose it.</summary>
    public required Stream Content { get; init; }

    public string? ContentType { get; init; }
}
