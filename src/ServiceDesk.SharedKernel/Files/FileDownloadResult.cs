using System.Text;
using Microsoft.AspNetCore.Http;

namespace ServiceDesk.SharedKernel.Files;

/// <summary>
/// Streams a stored file as a download (API_CONTRACTS §1.6, ARCHITECTURE §3.4): <c>Content-Disposition: attachment</c>
/// with an ASCII <c>filename</c> and an RFC 5987 <c>filename*</c>, <c>X-Content-Type-Options: nosniff</c>, the
/// stored (validated) content type (anything off the upload allowlist is sent as <c>application/octet-stream</c>)
/// and <c>Cache-Control: no-store</c>. Disposes the stream when done.
/// </summary>
/// <example><c>return new FileDownloadResult(stream, attachment.FileName, attachment.ContentType);</c></example>
public sealed class FileDownloadResult : IResult
{
    private const string _fallbackName = "download";
    private const string _fallbackContentType = "application/octet-stream";

    public FileDownloadResult(Stream content, string? fileName, string contentType)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        Content = content;
        FileName = fileName;
        ContentType = FileTypes.IsAllowedContentType(contentType) ? contentType : _fallbackContentType;
    }

    public Stream Content { get; }

    public string? FileName { get; }

    /// <summary>The stored content type when it is one the upload allowlist produces; otherwise <c>application/octet-stream</c>.</summary>
    public string ContentType { get; }

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        await using (Content)
        {
            var response = httpContext.Response;
            response.StatusCode = StatusCodes.Status200OK;
            response.ContentType = ContentType;
            if (Content.CanSeek)
            {
                response.ContentLength = Content.Length - Content.Position;
            }

            response.Headers.ContentDisposition = ContentDisposition(FileName);
            response.Headers.XContentTypeOptions = "nosniff";
            response.Headers.CacheControl = "no-store";

            await Content.CopyToAsync(response.Body, httpContext.RequestAborted);
        }
    }

    /// <summary>
    /// <c>attachment; filename="…"; filename*=UTF-8''…</c> (RFC 6266, RFC 5987). The name is sanitized first (path,
    /// CR/LF and other control characters removed); quotes become <c>_</c>. The <c>filename</c> fallback keeps only
    /// printable ASCII other than <c>"</c>, <c>\</c> and <c>%</c>; <c>filename*</c> percent-encodes everything outside
    /// RFC 5987 <c>attr-char</c>. The header value is therefore always plain ASCII with no quotes to escape.
    /// </summary>
    public static string ContentDisposition(string? fileName)
    {
        var name = UploadFileName.Sanitize(fileName).Replace('"', '_');
        if (name.Length == 0 || name.All(c => c == '.'))
        {
            name = _fallbackName;
        }

        var ascii = new StringBuilder(name.Length);
        foreach (var c in name)
        {
            ascii.Append(c is >= ' ' and <= '~' and not '"' and not '\\' and not '%' ? c : '_');
        }

        var encoded = new StringBuilder(name.Length * 3);
        foreach (var b in Encoding.UTF8.GetBytes(name))
        {
            if (IsAttrChar(b))
            {
                encoded.Append((char)b);
            }
            else
            {
                encoded.Append('%').Append(b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        return $"attachment; filename=\"{ascii}\"; filename*=UTF-8''{encoded}";
    }

    /// <summary>RFC 5987 <c>attr-char</c>: ALPHA / DIGIT / "!" / "#" / "$" / "&amp;" / "+" / "-" / "." / "^" / "_" / "`" / "|" / "~".</summary>
    private static bool IsAttrChar(byte b) =>
        b is (>= (byte)'a' and <= (byte)'z') or (>= (byte)'A' and <= (byte)'Z') or (>= (byte)'0' and <= (byte)'9')
            or (byte)'!' or (byte)'#' or (byte)'$' or (byte)'&' or (byte)'+' or (byte)'-' or (byte)'.'
            or (byte)'^' or (byte)'_' or (byte)'`' or (byte)'|' or (byte)'~';
}
