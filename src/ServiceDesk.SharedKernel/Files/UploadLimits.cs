namespace ServiceDesk.SharedKernel.Files;

/// <summary>Configuration section <c>Uploads</c>: the per-file and per-upload limits of REQUIREMENTS N-8.</summary>
public sealed class UploadLimits
{
    public const string SectionName = "Uploads";

    /// <summary>10 MB (10 × 1024 × 1024 bytes).</summary>
    public const long DefaultMaxFileBytes = 10L * 1024 * 1024;

    public const int DefaultMaxFilesPerUpload = 5;

    public long MaxFileBytes { get; set; } = DefaultMaxFileBytes;

    public int MaxFilesPerUpload { get; set; } = DefaultMaxFilesPerUpload;
}
