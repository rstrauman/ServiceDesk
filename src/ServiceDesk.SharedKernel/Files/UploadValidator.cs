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

/// <summary>The outcome of validating one file.</summary>
/// <param name="FileName">The sanitized file name to store as metadata (<see cref="UploadFileName.Sanitize"/>).</param>
/// <param name="Failure">Why the file was refused, or <see langword="null"/> when it is valid.</param>
/// <param name="ContentType">
/// The content type derived from the detected type (DB §4.6), never from the client's header. Set when the
/// extension is allowed.
/// </param>
public sealed record UploadValidationResult(string FileName, UploadFailure? Failure, string? ContentType)
{
    public bool IsValid => Failure is null;
}

/// <summary>
/// Upload validation for REQUIREMENTS N-8 (ARCHITECTURE §3.4) in two steps: a cheap <see cref="PreCheck"/> on the
/// name and declared size (plus <see cref="CheckCount"/>), then <see cref="ValidateAsync"/>, which streams the
/// content and checks that its signature matches the extension.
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
    public UploadValidationResult PreCheck(string? fileName, long declaredLength)
    {
        var name = UploadFileName.Sanitize(fileName);
        if (!FileTypes.TryGet(UploadFileName.ExtensionOf(name), out var type))
        {
            return new UploadValidationResult(name, UploadFailure.TypeNotAllowed, null);
        }

        UploadFailure? failure = declaredLength <= 0 ? UploadFailure.Empty
            : declaredLength > _limits.MaxFileBytes ? UploadFailure.TooLarge
            : null;
        return new UploadValidationResult(name, failure, type.ContentType);
    }

    /// <summary>
    /// Runs <see cref="PreCheck"/> on the actual length, then checks the whole content against the extension's
    /// signature. Reads only what it needs: the first bytes for images and PDF, the ZIP central directory for
    /// docx/xlsx (never decompressing entries), and the whole file, streamed, for text.
    /// </summary>
    /// <param name="content">
    /// A readable, seekable stream (e.g. <c>IFormFile.OpenReadStream()</c>). The whole stream is validated and it is
    /// left at position 0, ready for <see cref="IFileStorage.SaveAsync"/>.
    /// </param>
    public async Task<UploadValidationResult> ValidateAsync(string? fileName, Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!content.CanRead || !content.CanSeek)
        {
            throw new ArgumentException("The upload stream must be readable and seekable.", nameof(content));
        }

        var result = PreCheck(fileName, content.Length);
        if (!result.IsValid)
        {
            return result;
        }

        var type = FileTypes.Get(UploadFileName.ExtensionOf(result.FileName));
        try
        {
            content.Position = 0;
            var matches = await FileSignatures.MatchesAsync(type, content, _limits.MaxFileBytes, cancellationToken);
            return matches ? result : result with { Failure = UploadFailure.SignatureMismatch };
        }
        finally
        {
            content.Position = 0;
        }
    }
}
