using System.IO.Compression;
using System.Text;

namespace ServiceDesk.SharedKernel.Tests.Files;

/// <summary>Minimal in-memory files with the right (or deliberately wrong) signatures.</summary>
internal static class Samples
{
    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, (byte)'I', (byte)'H', (byte)'D', (byte)'R'];
    public static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0];
    public static readonly byte[] Gif87a = Encoding.ASCII.GetBytes("GIF87a\u0001\u0000\u0001\u0000");
    public static readonly byte[] Gif89a = Encoding.ASCII.GetBytes("GIF89a\u0001\u0000\u0001\u0000");
    public static readonly byte[] WebP = [.. "RIFF"u8, 0x24, 0, 0, 0, .. "WEBPVP8 "u8];
    public static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n%âã\n1 0 obj\n<<>>\nendobj\n");
    public static readonly byte[] Html = Encoding.ASCII.GetBytes("<!DOCTYPE html><html><script>alert(1)</script></html>");

    public static byte[] Docx => Zip("[Content_Types].xml", "_rels/.rels", "word/document.xml");

    public static byte[] Xlsx => Zip("[Content_Types].xml", "_rels/.rels", "xl/workbook.xml", "xl/worksheets/sheet1.xml");

    public static byte[] PlainZip => Zip("readme.txt", "word/document.xml");

    public static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>A ZIP whose entries hold a few bytes each. Entries are stored, not compressed.</summary>
    public static byte[] Zip(params string[] entryNames)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in entryNames)
            {
                using var entry = archive.CreateEntry(name, CompressionLevel.NoCompression).Open();
                entry.Write("<x/>"u8);
            }
        }

        return buffer.ToArray();
    }

    /// <summary><paramref name="header"/> followed by zero bytes, <paramref name="length"/> bytes in total.</summary>
    public static byte[] Padded(byte[] header, long length)
    {
        var bytes = new byte[length];
        header.CopyTo(bytes, 0);
        return bytes;
    }
}
