using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Options;

namespace ServiceDesk.SharedKernel.Files;

/// <summary>
/// Why an upload was refused (REQUIREMENTS N-8). The intended HTTP mapping (API_CONTRACTS §1.3) is applied by
/// endpoints: <see cref="TooLarge"/> and <see cref="TooManyFiles"/> → 413 <c>payload-too-large</c>;
/// <see cref="TypeNotAllowed"/> and <see cref="SignatureMismatch"/> → 415 <c>unsupported-media-type</c>.
/// </summary>
public enum UploadFailure
{
    /// <summary>The file is larger than <see cref="UploadLimits.MaxFileBytes"/>.</summary>
    TooLarge,

    /// <summary>The upload has more than <see cref="UploadLimits.MaxFilesPerUpload"/> files.</summary>
    TooManyFiles,

    /// <summary>The last extension is not on the allowlist (or there is none).</summary>
    TypeNotAllowed,

    /// <summary>The content does not match the extension (magic bytes, OOXML package or safe UTF-8 text).</summary>
    SignatureMismatch,

    /// <summary>The file has no content.</summary>
    Empty,
}

/// <summary>The outcome of <see cref="UploadValidator.ValidateAsync"/> for one file.</summary>
public sealed class UploadValidationResult
{
    private UploadValidationResult(string fileName, UploadFailure? failure, ValidatedUpload? upload)
    {
        FileName = fileName;
        Failure = failure;
        Upload = upload;
    }

    /// <summary>The sanitized file name (<see cref="UploadFileName.Sanitize"/>), e.g. for an error message.</summary>
    public string FileName { get; }

    /// <summary>Why the file was refused, or <see langword="null"/> when it is valid.</summary>
    public UploadFailure? Failure { get; }

    /// <summary>The file to pass to <see cref="IFileStorage.SaveAsync"/>; set only when the file is valid.</summary>
    public ValidatedUpload? Upload { get; }

    [MemberNotNullWhen(true, nameof(Upload))]
    public bool IsValid => Upload is not null;

    internal static UploadValidationResult Valid(ValidatedUpload upload) => new(upload.FileName, null, upload);

    internal static UploadValidationResult Refused(string fileName, UploadFailure failure) => new(fileName, failure, null);
}

/// <summary>
/// A file that passed every N-8 check. Only <see cref="UploadValidator"/> can create one, and
/// <see cref="IFileStorage.SaveAsync"/> accepts nothing else, so validation cannot be skipped.
/// </summary>
public sealed class ValidatedUpload
{
    internal ValidatedUpload(string fileName, string contentType, Stream content, long sizeBytes)
    {
        FileName = fileName;
        ContentType = contentType;
        Content = content;
        SizeBytes = sizeBytes;
    }

    /// <summary>The sanitized file name to store as metadata (DB §4.6 <c>FileName</c>).</summary>
    public string FileName { get; }

    /// <summary>Derived from the detected type (DB §4.6 <c>ContentType</c>), never from the client's header.</summary>
    public string ContentType { get; }

    /// <summary>The validated, seekable stream, at position 0. The caller still owns and disposes it.</summary>
    public Stream Content { get; }

    /// <summary>The validated length in bytes.</summary>
    public long SizeBytes { get; }
}

/// <summary>
/// Upload validation for REQUIREMENTS N-8 (ARCHITECTURE §3.4) in two steps: a cheap <see cref="PreCheck"/> on the
/// name and declared size (plus <see cref="CheckCount"/>), then <see cref="ValidateAsync"/>, which streams the
/// content, checks that its signature matches the extension and returns the <see cref="ValidatedUpload"/> that
/// <see cref="IFileStorage.SaveAsync"/> requires.
/// </summary>
public sealed class UploadValidator
{
    private readonly UploadLimits _limits;

    public UploadValidator(IOptions<UploadLimits> limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        _limits = limits.Value;
    }

    public UploadLimits Limits => _limits;

    /// <summary>Returns <see cref="UploadFailure.TooManyFiles"/> when the upload has more files than allowed.</summary>
    public UploadFailure? CheckCount(int fileCount) =>
        fileCount > _limits.MaxFilesPerUpload ? UploadFailure.TooManyFiles : null;

    /// <summary>Checks the extension allowlist and the declared size. Reads no content.</summary>
    /// <returns>Why the file would be refused, or <see langword="null"/> when it may be validated.</returns>
    public UploadFailure? PreCheck(string? fileName, long declaredLength) =>
        CheckNameAndLength(UploadFileName.Sanitize(fileName), declaredLength, out _);

    /// <summary>
    /// Runs <see cref="PreCheck"/> on the actual length, then checks the whole content against the extension's
    /// signature. Reads only what it needs: the first bytes for images and PDF, the ZIP central directory for
    /// docx/xlsx (never decompressing entries), and the whole file, streamed, for text.
    /// </summary>
    /// <param name="content">
    /// A readable, seekable stream (e.g. <c>IFormFile.OpenReadStream()</c>). The whole stream is validated and it is
    /// left at position 0; on success it becomes <see cref="ValidatedUpload.Content"/>.
    /// </param>
    public async Task<UploadValidationResult> ValidateAsync(string? fileName, Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!content.CanRead || !content.CanSeek)
        {
            throw new ArgumentException("The upload stream must be readable and seekable.", nameof(content));
        }

        var name = UploadFileName.Sanitize(fileName);
        var length = content.Length;
        if (CheckNameAndLength(name, length, out var type) is { } failure)
        {
            return UploadValidationResult.Refused(name, failure);
        }

        try
        {
            content.Position = 0;
            var matches = await FileSignatures.MatchesAsync(type!, content, _limits.MaxFileBytes, cancellationToken);
            return matches
                ? UploadValidationResult.Valid(new ValidatedUpload(name, type!.ContentType, content, length))
                : UploadValidationResult.Refused(name, UploadFailure.SignatureMismatch);
        }
        finally
        {
            content.Position = 0;
        }
    }

    private UploadFailure? CheckNameAndLength(string sanitizedName, long length, out FileType? type)
    {
        if (!FileTypes.TryGet(UploadFileName.ExtensionOf(sanitizedName), out type))
        {
            return UploadFailure.TypeNotAllowed;
        }

        return length <= 0 ? UploadFailure.Empty
            : length > _limits.MaxFileBytes ? UploadFailure.TooLarge
            : null;
    }
}
