using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace ServiceDesk.SharedKernel.Files;

/// <summary>Content checks per allowed type (REQUIREMENTS N-8). Each reads only what it needs.</summary>
internal static class FileSignatures
{
    /// <summary>OOXML packages have tens of parts; anything with more entries than this is refused unread.</summary>
    public const int MaxZipEntries = 1000;

    private const int _bufferSize = 81920;
    private const int _eocdLength = 22;
    private const uint _eocdSignature = 0x06054b50;

    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] _jpeg = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] _gif87a = "GIF87a"u8.ToArray();
    private static readonly byte[] _gif89a = "GIF89a"u8.ToArray();
    private static readonly byte[] _riff = "RIFF"u8.ToArray();
    private static readonly byte[] _webp = "WEBP"u8.ToArray();
    private static readonly byte[] _pdf = "%PDF-"u8.ToArray();
    private static readonly byte[] _zipLocalHeader = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] _utf8Bom = [0xEF, 0xBB, 0xBF];

    /// <summary>Lower-case markup that must not open a text file (after an optional BOM and whitespace).</summary>
    private static readonly byte[][] _markup =
    [
        .. new[] { "<!doctype", "<html", "<head", "<body", "<svg", "<script", "<iframe", "<?xml" }.Select(Encoding.ASCII.GetBytes),
    ];

    private static readonly int _markupProbeLength = _markup.Max(m => m.Length);

    public static async Task<bool> MatchesAsync(FileType type, Stream content, long maxBytes, CancellationToken cancellationToken) =>
        type.Kind switch
        {
            FileKind.Png => await StartsWithAsync(content, cancellationToken, _png),
            FileKind.Jpeg => await StartsWithAsync(content, cancellationToken, _jpeg),
            FileKind.Gif => await StartsWithAsync(content, cancellationToken, _gif87a, _gif89a),
            FileKind.WebP => await IsWebPAsync(content, cancellationToken),
            FileKind.Pdf => await StartsWithAsync(content, cancellationToken, _pdf),
            FileKind.Docx => await IsOoxmlPackageAsync(content, "word/document.xml", cancellationToken),
            FileKind.Xlsx => await IsOoxmlPackageAsync(content, "xl/workbook.xml", cancellationToken),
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
    /// A ZIP (local header at offset 0) whose central directory lists <c>[Content_Types].xml</c> and the main part.
    /// The entry count is read from the end-of-central-directory record first, so an archive with more than
    /// <see cref="MaxZipEntries"/> entries is refused before its directory is parsed. Entries are never decompressed.
    /// </summary>
    private static async Task<bool> IsOoxmlPackageAsync(Stream content, string mainPart, CancellationToken cancellationToken)
    {
        if (!(await ReadHeaderAsync(content, 4, cancellationToken)).AsSpan().SequenceEqual(_zipLocalHeader))
        {
            return false;
        }

        var entryCount = await ReadZipEntryCountAsync(content, cancellationToken);
        if (entryCount is null or > MaxZipEntries)
        {
            return false;
        }

        try
        {
            content.Position = 0;
            await using var archive = await ZipArchive.CreateAsync(content, ZipArchiveMode.Read, leaveOpen: true, entryNameEncoding: null, cancellationToken);
            if (archive.Entries.Count > MaxZipEntries)
            {
                return false;
            }

            var names = archive.Entries.Select(e => e.FullName).ToHashSet(StringComparer.Ordinal);
            return names.Contains("[Content_Types].xml") && names.Contains(mainPart);
        }
        catch (InvalidDataException)
        {
            return false; // not a well-formed ZIP
        }
    }

    /// <summary>
    /// The "total entries" field of the end-of-central-directory record, or <see langword="null"/> when there is no
    /// valid record or the archive is ZIP64 (not needed for files of at most 10 MB).
    /// </summary>
    private static async Task<int?> ReadZipEntryCountAsync(Stream content, CancellationToken cancellationToken)
    {
        // The record is 22 bytes plus a comment of at most 65535 bytes, at the very end.
        var tailLength = (int)Math.Min(content.Length, _eocdLength + ushort.MaxValue);
        if (tailLength < _eocdLength)
        {
            return null;
        }

        var tail = new byte[tailLength];
        content.Position = content.Length - tailLength;
        await content.ReadExactlyAsync(tail, cancellationToken);

        for (var i = tailLength - _eocdLength; i >= 0; i--)
        {
            var record = tail.AsSpan(i);
            if (BinaryPrimitives.ReadUInt32LittleEndian(record) != _eocdSignature)
            {
                continue;
            }

            var commentLength = BinaryPrimitives.ReadUInt16LittleEndian(record[20..]);
            if (i + _eocdLength + commentLength != tailLength)
            {
                continue; // signature bytes inside the comment, not the record
            }

            var totalEntries = BinaryPrimitives.ReadUInt16LittleEndian(record[10..]);
            return totalEntries == ushort.MaxValue ? null : totalEntries;
        }

        return null;
    }

    /// <summary>
    /// Valid UTF-8 (a BOM is allowed) with no NUL bytes over the whole file, and no HTML/SVG/script/XML markup at
    /// the start. Streamed with a fixed buffer, and never reads more than <paramref name="maxBytes"/> + 1 bytes.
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

                probe.Feed(chunk, total);
                total += read;
                if (total > maxBytes)
                {
                    return false;
                }

                // Throws on invalid bytes; flush: false keeps a sequence split across chunks pending.
                decoder.Convert(chunk, chars, flush: false, out _, out _, out _);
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

    /// <summary>Collects the first few non-whitespace bytes after an optional BOM, across chunks.</summary>
    private sealed class MarkupProbe
    {
        private readonly byte[] _prefix = new byte[_markupProbeLength];
        private int _length;

        public void Feed(ReadOnlySpan<byte> chunk, long offset)
        {
            for (var i = 0; i < chunk.Length && _length < _prefix.Length; i++)
            {
                var position = offset + i;
                var b = chunk[i];
                if (position < _utf8Bom.Length && b == _utf8Bom[position])
                {
                    continue;
                }

                if (_length == 0 && b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or 0x0B or 0x0C)
                {
                    continue;
                }

                _prefix[_length++] = b is >= (byte)'A' and <= (byte)'Z' ? (byte)(b + 32) : b;
            }
        }

        public bool FoundMarkup()
        {
            var prefix = _prefix.AsSpan(0, _length);
            foreach (var markup in _markup)
            {
                if (prefix.StartsWith(markup))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
