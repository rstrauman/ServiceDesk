using System.Buffers;
using System.Text;

namespace ServiceDesk.SharedKernel.Files;

/// <summary>Content checks per allowed type (REQUIREMENTS N-8). Each reads only what it needs.</summary>
internal static class FileSignatures
{
    private const int _bufferSize = 81920;

    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] _jpeg = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] _gif87a = "GIF87a"u8.ToArray();
    private static readonly byte[] _gif89a = "GIF89a"u8.ToArray();
    private static readonly byte[] _riff = "RIFF"u8.ToArray();
    private static readonly byte[] _webp = "WEBP"u8.ToArray();
    private static readonly byte[] _pdf = "%PDF-"u8.ToArray();

    /// <summary>
    /// Lower-case markup that must not open a text file (after any BOMs and whitespace), so a browser that ignores
    /// <c>nosniff</c> has nothing to render. A bare <c>&lt;</c> is fine: syslog lines start with <c>&lt;34&gt;</c>.
    /// </summary>
    private static readonly string[] _markup =
    [
        "<!--", "<!doctype", "<?xml", "<html", "<head", "<body", "<meta", "<style", "<script", "<iframe", "<svg",
        "<img", "<object", "<embed", "<math",
    ];

    /// <summary>Longest token, plus one character for <c>&lt;a</c> followed by whitespace.</summary>
    private static readonly int _markupProbeLength = _markup.Max(m => m.Length) + 1;

    public static async Task<bool> MatchesAsync(FileType type, Stream content, long maxBytes, CancellationToken cancellationToken) =>
        type.Kind switch
        {
            FileKind.Png => await StartsWithAsync(content, cancellationToken, _png),
            FileKind.Jpeg => await StartsWithAsync(content, cancellationToken, _jpeg),
            FileKind.Gif => await StartsWithAsync(content, cancellationToken, _gif87a, _gif89a),
            FileKind.WebP => await IsWebPAsync(content, cancellationToken),
            FileKind.Pdf => await StartsWithAsync(content, cancellationToken, _pdf),
            FileKind.Docx => await OoxmlPackage.IsPackageAsync(content, OoxmlPackage.WordDocument, cancellationToken),
            FileKind.Xlsx => await OoxmlPackage.IsPackageAsync(content, OoxmlPackage.ExcelWorkbook, cancellationToken),
            FileKind.Text => await IsSafeTextAsync(content, maxBytes, cancellationToken),
            _ => false,
        };

    private static async Task<byte[]> ReadHeaderAsync(Stream content, int length, CancellationToken cancellationToken)
    {
        var header = new byte[length];
        var read = await content.ReadAtLeastAsync(header, length, throwOnEndOfStream: false, cancellationToken);
        return header[..read];
    }

    private static async Task<bool> StartsWithAsync(Stream content, CancellationToken cancellationToken, params byte[][] signatures)
    {
        var header = await ReadHeaderAsync(content, signatures.Max(s => s.Length), cancellationToken);
        return signatures.Any(s => header.AsSpan().StartsWith(s));
    }

    /// <summary><c>RIFF</c>, a 4-byte size, then <c>WEBP</c>.</summary>
    private static async Task<bool> IsWebPAsync(Stream content, CancellationToken cancellationToken)
    {
        var header = await ReadHeaderAsync(content, 12, cancellationToken);
        return header.Length == 12 && header.AsSpan(0, 4).SequenceEqual(_riff) && header.AsSpan(8, 4).SequenceEqual(_webp);
    }

    /// <summary>
    /// Valid UTF-8 (a BOM is allowed) with no NUL bytes over the whole file, and no HTML/SVG/script/XML markup at
    /// the start (checked on the decoded text). Streamed with a fixed buffer, and never reads more than <paramref name="maxBytes"/> + 1 bytes.
    /// </summary>
    private static async Task<bool> IsSafeTextAsync(Stream content, long maxBytes, CancellationToken cancellationToken)
    {
        var decoder = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetDecoder();
        var probe = new MarkupProbe();
        var buffer = ArrayPool<byte>.Shared.Rent(_bufferSize);
        var chars = ArrayPool<char>.Shared.Rent(_bufferSize + 4); // a chunk plus up to 3 pending bytes
        try
        {
            long total = 0;
            int read;
            while ((read = await content.ReadAsync(buffer.AsMemory(0, _bufferSize), cancellationToken)) > 0)
            {
                var chunk = buffer.AsSpan(0, read);
                if (chunk.Contains((byte)0))
                {
                    return false;
                }

                total += read;
                if (total > maxBytes)
                {
                    return false;
                }

                // Throws on invalid bytes; flush: false keeps a sequence split across chunks pending.
                decoder.Convert(chunk, chars, flush: false, out _, out var charsUsed, out _);
                probe.Feed(chars.AsSpan(0, charsUsed));
            }

            decoder.Convert([], chars, flush: true, out _, out _, out _); // a truncated sequence at the end is invalid
            return !probe.FoundMarkup();
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
            ArrayPool<char>.Shared.Return(chars);
        }
    }

    /// <summary>Collects the first few characters after any BOMs (U+FEFF) and Unicode whitespace, across chunks.</summary>
    private sealed class MarkupProbe
    {
        private readonly char[] _prefix = new char[_markupProbeLength];
        private int _length;

        public void Feed(ReadOnlySpan<char> chunk)
        {
            for (var i = 0; i < chunk.Length && _length < _prefix.Length; i++)
            {
                var c = chunk[i];
                if (_length == 0 && (c == '\uFEFF' || char.IsWhiteSpace(c)))
                {
                    continue;
                }

                _prefix[_length++] = char.ToLowerInvariant(c);
            }
        }

        public bool FoundMarkup()
        {
            ReadOnlySpan<char> prefix = _prefix.AsSpan(0, _length);
            foreach (var markup in _markup)
            {
                if (prefix.StartsWith(markup, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return prefix.Length >= 3 && prefix.StartsWith("<a", StringComparison.Ordinal) && char.IsWhiteSpace(prefix[2]);
        }
    }
}
