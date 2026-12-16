using System.Diagnostics.CodeAnalysis;

namespace ServiceDesk.SharedKernel.Files;

internal enum FileKind
{
    Png,
    Jpeg,
    Gif,
    WebP,
    Pdf,
    Docx,
    Xlsx,
    Text,
}

internal sealed record FileType(FileKind Kind, string ContentType);

/// <summary>The N-8 allowlist, keyed by lower-case extension. Everything else is refused.</summary>
internal static class FileTypes
{
    private static readonly Dictionary<string, FileType> _byExtension = new(StringComparer.Ordinal)
    {
        ["png"] = new(FileKind.Png, "image/png"),
        ["jpg"] = new(FileKind.Jpeg, "image/jpeg"),
        ["jpeg"] = new(FileKind.Jpeg, "image/jpeg"),
        ["gif"] = new(FileKind.Gif, "image/gif"),
        ["webp"] = new(FileKind.WebP, "image/webp"),
        ["pdf"] = new(FileKind.Pdf, "application/pdf"),
        ["txt"] = new(FileKind.Text, "text/plain; charset=utf-8"),
        ["log"] = new(FileKind.Text, "text/plain; charset=utf-8"),
        ["csv"] = new(FileKind.Text, "text/csv; charset=utf-8"),
        ["docx"] = new(FileKind.Docx, "application/vnd.openxmlformats-officedocument.wordprocessingml.document"),
        ["xlsx"] = new(FileKind.Xlsx, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"),
    };

    public static bool TryGet(string extension, [NotNullWhen(true)] out FileType? type) =>
        _byExtension.TryGetValue(extension, out type);

    /// <summary>True for a content type this allowlist produces (ordinal, case-insensitive).</summary>
    public static bool IsAllowedContentType(string contentType) =>
        _byExtension.Values.Any(t => string.Equals(t.ContentType, contentType, StringComparison.OrdinalIgnoreCase));
}
