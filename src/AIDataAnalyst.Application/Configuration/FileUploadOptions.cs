namespace AIDataAnalyst.Application.Configuration;

/// <summary>Limits and storage location for uploads. Bound from the <c>FileUpload</c> configuration section.</summary>
public sealed class FileUploadOptions
{
    public const string SectionName = "FileUpload";

    /// <summary>
    /// Hard ceiling on upload size. Enforced in three places — Kestrel, the multipart form reader
    /// and the upload validator — because any one of them alone can be bypassed by configuration.
    /// </summary>
    public long MaxFileSizeBytes { get; set; } = 50L * 1024 * 1024;

    /// <summary>Allowed extensions, lower-case and dot-prefixed.</summary>
    public string[] AllowedExtensions { get; set; } = { ".csv", ".xlsx" };

    /// <summary>Root folder for dataset storage. Relative paths resolve against the content root.</summary>
    public string StorageRootPath { get; set; } = "storage";

    /// <summary>Reject files smaller than this; a header-only CSV has nothing to analyse.</summary>
    public int MinFileSizeBytes { get; set; } = 8;
}
