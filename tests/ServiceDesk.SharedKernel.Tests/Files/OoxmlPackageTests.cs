using Microsoft.Extensions.Options;
using ServiceDesk.SharedKernel.Files;

namespace ServiceDesk.SharedKernel.Tests.Files;

/// <summary>
/// B-007 AC 3 (security review S1): docx/xlsx are checked by a bounded walk of the ZIP central directory. Malformed or
/// ambiguous structures are a signature mismatch, never an exception, and never cost more than 1000 headers.
/// </summary>
public sealed class OoxmlPackageTests
{
    private const int _maxEntries = 1000;
    private const int _eocdTail = 22 + ushort.MaxValue;

    private static readonly UploadValidator _validator = new(Options.Create(new UploadLimits()));

    private static readonly string[] _docxParts = ["[Content_Types].xml", "_rels/.rels", "word/document.xml"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Real_docx_and_xlsx_from_a_zip_library_pass()
    {
        Assert.True((await ValidateAsync("a.docx", Samples.Docx)).IsValid);
        Assert.True((await ValidateAsync("a.xlsx", Samples.Xlsx)).IsValid);
    }

    [Fact]
    public async Task Hand_built_package_passes_so_the_negatives_below_test_one_fault_each()
    {
        Assert.True((await ValidateAsync("a.docx", Samples.RawZip(_docxParts))).IsValid);
        Assert.True((await ValidateAsync("a.docx", Samples.RawZip(_docxParts, comment: "made by hand"u8.ToArray()))).IsValid);
    }

    [Fact]
    public async Task More_than_1000_headers_behind_an_eocd_claiming_5_is_rejected_after_at_most_1000_headers()
    {
        const string filler = "x/0000.xml"; // 10 bytes: never the length of a required name, so never read
        string[] names = [.. _docxParts, .. Enumerable.Repeat(filler, 5000)];
        await using var content = new CountingStream(Samples.RawZip(names, claimedEntries: 5));

        var result = await _validator.ValidateAsync("big.docx", content, Ct);

        Assert.Equal(UploadFailure.SignatureMismatch, result.Failure);
        // Local header, EOCD tail, and the fixed part of at most 1000 headers plus the 3 short names that are read.
        long bound = 4 + _eocdTail + (_maxEntries * 46L) + _docxParts.Sum(n => n.Length);
        Assert.True(content.BytesRead <= bound, $"read {content.BytesRead} bytes, expected at most {bound}");
    }

    [Fact]
    public async Task An_eocd_claiming_more_than_1000_entries_is_rejected()
    {
        string[] names = [.. _docxParts, .. Enumerable.Repeat("x/0000.xml", 1001)];

        Assert.Equal(UploadFailure.SignatureMismatch, (await ValidateAsync("big.docx", Samples.RawZip(names))).Failure);
    }

    [Fact]
    public async Task Exactly_1000_entries_pass()
    {
        string[] names = [.. _docxParts, .. Enumerable.Repeat("x/0000.xml", _maxEntries - _docxParts.Length)];

        Assert.True((await ValidateAsync("big.docx", Samples.RawZip(names))).IsValid);
    }

    [Fact]
    public async Task Two_eocd_records_are_rejected()
    {
        // The second signature sits in the comment: which record is real is ambiguous.
        byte[] comment = [.. "x"u8, 0x50, 0x4B, 0x05, 0x06, .. new byte[18]];

        Assert.Equal(UploadFailure.SignatureMismatch, (await ValidateAsync("a.docx", Samples.RawZip(_docxParts, comment: comment))).Failure);
    }

    [Theory]
    [InlineData(0u)] // overlaps the local header
    [InlineData(10_000_000u)] // past the end of the file
    [InlineData(0xFFFFFF00u)]
    [InlineData(0xFFFFFFFFu)] // ZIP64 marker
    public async Task Directory_offset_out_of_range_is_rejected(uint offset) =>
        Assert.Equal(UploadFailure.SignatureMismatch, (await ValidateAsync("a.docx", Samples.RawZip(_docxParts, directoryOffset: offset))).Failure);

    [Fact]
    public async Task Directory_size_reaching_into_the_eocd_is_rejected()
    {
        var zip = Samples.RawZip(_docxParts);
        var size = (uint)(zip.Length - 22 - Samples.RawZipDirectoryOffset + 1);

        Assert.Equal(UploadFailure.SignatureMismatch, (await ValidateAsync("a.docx", Samples.RawZip(_docxParts, directorySize: size))).Failure);
    }

    [Fact]
    public async Task Truncated_central_directory_is_rejected()
    {
        // The declared size ends 10 bytes into the last header's name.
        var actual = (uint)_docxParts.Sum(n => 46 + n.Length);

        Assert.Equal(UploadFailure.SignatureMismatch, (await ValidateAsync("a.docx", Samples.RawZip(_docxParts, directorySize: actual - 10))).Failure);
    }

    [Fact]
    public async Task Fewer_headers_than_the_eocd_claims_is_rejected() =>
        Assert.Equal(UploadFailure.SignatureMismatch, (await ValidateAsync("a.docx", Samples.RawZip(_docxParts, claimedEntries: 4))).Failure);

    [Theory]
    [InlineData(28)] // name length
    [InlineData(30)] // extra field length
    [InlineData(32)] // comment length
    public async Task A_length_field_beyond_the_directory_is_rejected(int field)
    {
        var zip = Samples.RawZip(_docxParts);
        zip[Samples.RawZipDirectoryOffset + field] = 0xFF;
        zip[Samples.RawZipDirectoryOffset + field + 1] = 0xFF;

        Assert.Equal(UploadFailure.SignatureMismatch, (await ValidateAsync("a.docx", zip)).Failure);
    }

    [Fact]
    public async Task A_bad_header_signature_is_rejected()
    {
        var zip = Samples.RawZip(_docxParts);
        zip[Samples.RawZipDirectoryOffset + 2] = 0x07;

        Assert.Equal(UploadFailure.SignatureMismatch, (await ValidateAsync("a.docx", zip)).Failure);
    }

    [Fact]
    public async Task Zip64_and_multi_disk_records_are_rejected()
    {
        var zip64 = Samples.RawZip(_docxParts, claimedEntries: ushort.MaxValue);
        var multiDisk = Samples.RawZip(_docxParts);
        multiDisk[multiDisk.Length - 22 + 4] = 1; // number of this disk

        Assert.Equal(UploadFailure.SignatureMismatch, (await ValidateAsync("a.docx", zip64)).Failure);
        Assert.Equal(UploadFailure.SignatureMismatch, (await ValidateAsync("a.docx", multiDisk)).Failure);
    }

    [Fact]
    public async Task Random_corruption_never_throws()
    {
        var random = new Random(7);
        var original = Samples.Docx;
        for (var i = 0; i < 500; i++)
        {
            var zip = (byte[])original.Clone();
            for (var j = 0; j < 4; j++)
            {
                zip[random.Next(4, zip.Length)] = (byte)random.Next(256);
            }

            var result = await ValidateAsync("a.docx", zip); // must not throw
            Assert.True(result.IsValid || result.Failure == UploadFailure.SignatureMismatch);
        }
    }

    private static async Task<UploadValidationResult> ValidateAsync(string name, byte[] content)
    {
        using var stream = new MemoryStream(content, writable: false);
        return await _validator.ValidateAsync(name, stream, Ct);
    }

    /// <summary>Counts the bytes handed out, so a test can prove how much of a file was read.</summary>
    private sealed class CountingStream(byte[] content) : MemoryStream(content, writable: false)
    {
        public long BytesRead { get; private set; }

        public override int Read(byte[] buffer, int offset, int count) => Count(base.Read(buffer, offset, count));

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        // Every read path of a MemoryStream subclass ends in Read(byte[], int, int), the only one that counts.
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(Read(buffer.Span));
        }

        private int Count(int read)
        {
            BytesRead += read;
            return read;
        }
    }
}
