using System.Globalization;
using System.Text;

namespace ServiceDesk.SharedKernel.Files;

/// <summary>
/// The user's file name as metadata only (DB §4.6 <c>FileName</c>, ARCHITECTURE §3.4): never used in a path.
/// </summary>
public static class UploadFileName
{
    public const int MaxLength = 255;

    /// <summary>Longest extension kept intact when a long name is truncated.</summary>
    private const int _maxPreservedExtension = 16;

    /// <summary>
    /// Strips any client path (both <c>/</c> and <c>\</c>), removes control and invisible formatting characters
    /// (e.g. CR, LF, NUL, U+2028/U+2029, right-to-left override), trims whitespace and truncates to <see cref="MaxLength"/>
    /// characters, keeping a short extension intact. Returns an empty string when nothing is left.
    /// </summary>
    public static string Sanitize(string? fileName)
    {
        if (string.IsNullOrEmpty(fileName))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(fileName.Length);
        foreach (var c in fileName)
        {
            if (c is '/' or '\\')
            {
                builder.Clear(); // keep only the last path segment
            }
            else if (!IsRemoved(c))
            {
                builder.Append(c);
            }
        }

        var name = builder.ToString().Trim();
        if (name.Length <= MaxLength)
        {
            return name;
        }

        var dot = name.LastIndexOf('.');
        var extension = dot >= 0 && name.Length - dot <= _maxPreservedExtension ? name[dot..] : string.Empty;
        return Cut(name, MaxLength - extension.Length) + extension;
    }

    /// <summary>
    /// The lower-case text after the last dot, or an empty string when there is none or it is not plain ASCII
    /// (so e.g. <c>GİF</c> can never lower-case its way onto the allowlist).
    /// </summary>
    public static string ExtensionOf(string sanitizedFileName)
    {
        ArgumentNullException.ThrowIfNull(sanitizedFileName);
        var dot = sanitizedFileName.LastIndexOf('.');
        if (dot < 0)
        {
            return string.Empty;
        }

        var extension = sanitizedFileName[(dot + 1)..];
        return Ascii.IsValid(extension) ? extension.ToLowerInvariant() : string.Empty;
    }

    private static bool IsRemoved(char c) =>
        char.IsControl(c) || CharUnicodeInfo.GetUnicodeCategory(c)
            is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;

    /// <summary>Cuts to <paramref name="length"/> characters without splitting a surrogate pair.</summary>
    private static string Cut(string value, int length)
    {
        if (length > 0 && char.IsHighSurrogate(value[length - 1]))
        {
            length--;
        }

        return value[..length];
    }
}
