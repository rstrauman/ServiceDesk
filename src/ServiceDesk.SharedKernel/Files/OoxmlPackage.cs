using System.Buffers.Binary;

namespace ServiceDesk.SharedKernel.Files;

/// <summary>
/// A bounded check that a ZIP is an OOXML package (REQUIREMENTS N-8). It reads the end-of-central-directory (EOCD)
/// record and walks at most <see cref="MaxEntries"/> central-directory headers, reading only the names it compares.
/// Nothing is decompressed, nothing is allocated per entry, and any malformed structure is a mismatch, never an
/// exception.
/// </summary>
internal static class OoxmlPackage
{
    /// <summary>OOXML packages have tens of parts; a directory with more headers than this is refused.</summary>
    public const int MaxEntries = 1000;

    private const int _localHeaderLength = 30;
    private const int _eocdLength = 22;
    private const int _centralHeaderLength = 46;
    private const uint _localHeaderSignature = 0x04034b50;
    private const uint _centralHeaderSignature = 0x02014b50;
    private const uint _zip64LocatorSignature = 0x07064b50;
    private const int _zip64LocatorLength = 20;

    private static readonly byte[] _eocdSignature = [0x50, 0x4B, 0x05, 0x06];
    private static readonly byte[] _contentTypes = "[Content_Types].xml"u8.ToArray();

    public static readonly byte[] WordDocument = "word/document.xml"u8.ToArray();
    public static readonly byte[] ExcelWorkbook = "xl/workbook.xml"u8.ToArray();

    /// <summary>
    /// True when <paramref name="content"/> (seekable) starts with a ZIP local header and its central directory lists
    /// <c>[Content_Types].xml</c> and <paramref name="mainPart"/>.
    /// </summary>
    public static async Task<bool> IsPackageAsync(Stream content, byte[] mainPart, CancellationToken cancellationToken)
    {
        try
        {
            return await CheckAsync(content, mainPart, cancellationToken);
        }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidDataException)
        {
            // EndOfStreamException (an IOException) or ArgumentOutOfRangeException: a malformed archive.
            return false;
        }
    }

    private static async Task<bool> CheckAsync(Stream content, byte[] mainPart, CancellationToken cancellationToken)
    {
        var length = content.Length;
        if (length < _localHeaderLength + _eocdLength)
        {
            return false;
        }

        var fixedHeader = new byte[_centralHeaderLength];
        content.Position = 0;
        await content.ReadExactlyAsync(fixedHeader.AsMemory(0, 4), cancellationToken);
        if (BinaryPrimitives.ReadUInt32LittleEndian(fixedHeader) != _localHeaderSignature)
        {
            return false;
        }

        if (await ReadDirectoryLocationAsync(content, cancellationToken) is not { } directory)
        {
            return false;
        }

        // Walk the central directory: at most MaxEntries headers, each fully inside the declared size.
        var hasContentTypes = false;
        var hasMainPart = false;
        var name = new byte[Math.Max(_contentTypes.Length, mainPart.Length)];
        long consumed = 0;
        var visited = 0;
        while (consumed < directory.Size)
        {
            if (visited == MaxEntries)
            {
                return false; // more headers than any OOXML package needs
            }

            if (directory.Size - consumed < _centralHeaderLength)
            {
                return false;
            }

            content.Position = directory.Offset + consumed;
            await content.ReadExactlyAsync(fixedHeader, cancellationToken);
            if (BinaryPrimitives.ReadUInt32LittleEndian(fixedHeader) != _centralHeaderSignature)
            {
                return false;
            }

            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(fixedHeader.AsSpan(28));
            int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(fixedHeader.AsSpan(30));
            int commentLength = BinaryPrimitives.ReadUInt16LittleEndian(fixedHeader.AsSpan(32));
            long headerLength = _centralHeaderLength + nameLength + extraLength + commentLength;
            if (headerLength > directory.Size - consumed)
            {
                return false; // name, extra field or comment runs past the directory
            }

            // Only names with the length of a required part are read and compared.
            if (nameLength == _contentTypes.Length || nameLength == mainPart.Length)
            {
                var span = name.AsMemory(0, nameLength);
                await content.ReadExactlyAsync(span, cancellationToken);
                hasContentTypes |= span.Span.SequenceEqual(_contentTypes);
                hasMainPart |= span.Span.SequenceEqual(mainPart);
            }

            consumed += headerLength;
            visited++;
        }

        return visited == directory.Entries && hasContentTypes && hasMainPart;
    }

    /// <summary>
    /// Finds and validates the EOCD record: exactly one EOCD signature in the tail, a comment that ends exactly at
    /// the end of the file, a single disk, no ZIP64, at most <see cref="MaxEntries"/> entries, and a central directory
    /// that lies after the first local header and before the record.
    /// </summary>
    private static async Task<(long Offset, long Size, int Entries)?> ReadDirectoryLocationAsync(Stream content, CancellationToken cancellationToken)
    {
        var length = content.Length;
        var tailLength = (int)Math.Min(length, _eocdLength + ushort.MaxValue);
        var tail = new byte[tailLength];
        content.Position = length - tailLength;
        await content.ReadExactlyAsync(tail, cancellationToken);

        var span = tail.AsSpan();
        var at = span.LastIndexOf(_eocdSignature);
        if (at < 0 || span[..at].IndexOf(_eocdSignature) >= 0 || tailLength - at < _eocdLength)
        {
            return null; // none, or more than one: ambiguous
        }

        var record = span[at..];
        var commentLength = BinaryPrimitives.ReadUInt16LittleEndian(record[20..]);
        if (at + _eocdLength + commentLength != tailLength)
        {
            return null;
        }

        var disk = BinaryPrimitives.ReadUInt16LittleEndian(record[4..]);
        var directoryDisk = BinaryPrimitives.ReadUInt16LittleEndian(record[6..]);
        var entriesOnDisk = BinaryPrimitives.ReadUInt16LittleEndian(record[8..]);
        var entries = BinaryPrimitives.ReadUInt16LittleEndian(record[10..]);
        var size = BinaryPrimitives.ReadUInt32LittleEndian(record[12..]);
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(record[16..]);
        if (disk != 0 || directoryDisk != 0 || entriesOnDisk != entries
            || entries == ushort.MaxValue || size == uint.MaxValue || offset == uint.MaxValue)
        {
            return null; // multi-disk or ZIP64
        }

        if (at >= _zip64LocatorLength
            && BinaryPrimitives.ReadUInt32LittleEndian(span[(at - _zip64LocatorLength)..]) == _zip64LocatorSignature)
        {
            return null; // ZIP64 locator in front of the record
        }

        if (entries > MaxEntries)
        {
            return null;
        }

        var eocdPosition = length - tailLength + at;
        if (offset < _localHeaderLength || (long)offset + size > eocdPosition)
        {
            return null; // the directory must lie after the first local header and before the record
        }

        return (offset, size, entries);
    }
}
