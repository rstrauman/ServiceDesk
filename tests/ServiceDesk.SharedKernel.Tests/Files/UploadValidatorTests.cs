using System.Text;
using Microsoft.Extensions.Options;
using ServiceDesk.SharedKernel.Files;

namespace ServiceDesk.SharedKernel.Tests.Files;

/// <summary>B-007 AC 3 and AC 5: the N-8 allowlist, signatures, limits and the derived content type.</summary>
public sealed class UploadValidatorTests
{
    private const long _tenMb = 10L * 1024 * 1024;

    private static readonly UploadValidator _validator = new(Options.Create(new UploadLimits()));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, byte[], string> AllowedFiles => new()
    {
        { "screen.png", Samples.Png, "image/png" },
        { "photo.jpg", Samples.Jpeg, "image/jpeg" },
        { "photo.jpeg", Samples.Jpeg, "image/jpeg" },
        { "old.gif", Samples.Gif87a, "image/gif" },
        { "anim.gif", Samples.Gif89a, "image/gif" },
        { "pic.webp", Samples.WebP, "image/webp" },
        { "manual.pdf", Samples.Pdf, "application/pdf" },
        { "notes.txt", Samples.Text("Printer on floor 3 is jammed.\r\nPlease help."), "text/plain; charset=utf-8" },
        { "app.log", Samples.Text("2026-12-15T10:00:00Z ERROR something < 5 failed"), "text/plain; charset=utf-8" },
        { "export.csv", Samples.Text("id,name\n1,\"Zoë <ok>\"\n"), "text/csv; charset=utf-8" },
        { "bom.txt", [0xEF, 0xBB, 0xBF, .. Samples.Text("Grüße, 日本語, emoji 😀")], "text/plain; charset=utf-8" },
        { "report.docx", Samples.Docx, "application/vnd.openxmlformats-officedocument.wordprocessingml.document" },
        { "budget.xlsx", Samples.Xlsx, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" },
    };

    [Theory]
    [MemberData(nameof(AllowedFiles))]
    public async Task N8_allowed_type_with_matching_signature_is_accepted_with_derived_content_type(string name, byte[] content, string contentType)
    {
        var result = await ValidateAsync(name, content);

        Assert.True(result.IsValid, $"{name}: {result.Failure}");
        Assert.Equal(contentType, result.Upload.ContentType);
        Assert.Equal(name, result.Upload.FileName);
        Assert.Equal(content.Length, result.Upload.SizeBytes);
    }

    [Theory]
    [InlineData("SCREEN.PNG")]
    [InlineData("Photo.JpEg")]
    [InlineData("REPORT.DOCX")]
    public async Task N8_uppercase_extensions_are_allowed(string name)
    {
        var extension = name[(name.LastIndexOf('.') + 1)..].ToLowerInvariant();
        var content = extension switch
        {
            "png" => Samples.Png,
            "jpeg" => Samples.Jpeg,
            _ => Samples.Docx,
        };

        var result = await ValidateAsync(name, content);

        Assert.True(result.IsValid, $"{name}: {result.Failure}");
    }

    [Theory]
    [InlineData("drawing.svg")]
    [InlineData("page.html")]
    [InlineData("page.htm")]
    [InlineData("archive.zip")]
    [InlineData("setup.exe")]
    [InlineData("README")]
    [InlineData("x.png.html")]
    [InlineData("x.png.")]
    [InlineData("")]
    [InlineData(null)]
    public async Task N8_types_off_the_allowlist_are_rejected_by_last_extension(string? name)
    {
        // Content that would pass as PNG: only the extension decides here.
        var result = await ValidateAsync(name, Samples.Png);

        Assert.Equal(UploadFailure.TypeNotAllowed, result.Failure);
        Assert.Null(result.Upload);
    }

    [Fact]
    public async Task N8_double_extension_is_judged_by_the_last_one()
    {
        Assert.True((await ValidateAsync("x.html.png", Samples.Png)).IsValid);
        Assert.Equal(UploadFailure.TypeNotAllowed, (await ValidateAsync("x.png.html", Samples.Html)).Failure);
    }

    [Theory]
    [InlineData("evil.png")]
    [InlineData("evil.jpg")]
    [InlineData("evil.gif")]
    [InlineData("evil.webp")]
    [InlineData("evil.pdf")]
    public async Task N8_png_that_is_really_html_is_rejected(string name)
    {
        var result = await ValidateAsync(name, Samples.Html);

        Assert.Equal(UploadFailure.SignatureMismatch, result.Failure);
    }

    public static TheoryData<string, byte[]> MismatchedFiles => new()
    {
        { "photo.jpg", Samples.Png },
        { "screen.png", Samples.Jpeg },
        { "anim.gif", Samples.Text("GIF88a not really") },
        { "pic.webp", [.. "RIFF"u8, 0x24, 0, 0, 0, .. "WAVEfmt "u8] },
        { "pic.webp", "RIFF"u8.ToArray() },
        { "report.docx", Samples.PlainZip },
        { "report.docx", Samples.Xlsx },
        { "budget.xlsx", Samples.Docx },
        { "budget.xlsx", Samples.Zip("[Content_Types].xml") },
        { "report.docx", [0x50, 0x4B, 0x03, 0x04, .. Samples.Text("not really a zip at all")] },
        { "report.docx", Samples.Pdf },
        { "nul.txt", Samples.Text("hello\0world") },
        { "utf16.txt", [0xFF, 0xFE, (byte)'h', 0, (byte)'i', 0] },
        { "latin1.txt", [(byte)'c', (byte)'a', (byte)'f', 0xE9] },
        { "truncated.txt", [(byte)'o', (byte)'k', 0xE2, 0x82] },
        { "overlong.txt", [0xC0, 0xAF] },
        { "image.txt", Samples.Text("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>") },
        { "page.txt", Samples.Html },
        { "page.log", Samples.Text("  \r\n\t<HTML><body>hi</body></HTML>") },
        { "bom.csv", [0xEF, 0xBB, 0xBF, .. Samples.Text("\n<script>alert(1)</script>")] },
        { "doc.txt", Samples.Text("<?xml version=\"1.0\"?><svg/>") },
    };

    [Theory]
    [MemberData(nameof(MismatchedFiles))]
    public async Task N8_content_that_does_not_match_the_extension_is_rejected(string name, byte[] content)
    {
        var result = await ValidateAsync(name, content);

        Assert.Equal(UploadFailure.SignatureMismatch, result.Failure);
    }

    [Theory]
    [InlineData("<!-- comment -->")]
    [InlineData("<!DOCTYPE html>")]
    [InlineData("<?xml version=\"1.0\"?>")]
    [InlineData("<html>")]
    [InlineData("<HEAD>")]
    [InlineData("<body onload=x()>")]
    [InlineData("<meta http-equiv=refresh content=0;url=//evil>")]
    [InlineData("<style>*{}</style>")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("<iframe src=//evil>")]
    [InlineData("<svg onload=alert(1)>")]
    [InlineData("<img src=x onerror=alert(1)>")]
    [InlineData("<a href=//evil>click</a>")]
    [InlineData("<a\thref=//evil>")]
    [InlineData("<object data=x>")]
    [InlineData("<embed src=x>")]
    [InlineData("<math><mi>x</mi></math>")]
    public async Task N8_text_starting_with_markup_is_rejected(string start)
    {
        var result = await ValidateAsync("notes.txt", Samples.Text(start + "\nrest"));

        Assert.Equal(UploadFailure.SignatureMismatch, result.Failure);
    }

    [Theory]
    [InlineData("\uFEFF\uFEFF<html>")] // several BOMs
    [InlineData("\u00A0\u00A0<svg>")] // no-break spaces
    [InlineData("\u3000<script>")] // ideographic space
    [InlineData("\u2028\u2029 \t\r\n<img src=x>")] // line and paragraph separators
    [InlineData("\uFEFF \u00A0\uFEFF<!--")]
    public async Task N8_markup_after_boms_and_unicode_whitespace_is_rejected(string start)
    {
        var result = await ValidateAsync("notes.txt", Samples.Text(start + " x"));

        Assert.Equal(UploadFailure.SignatureMismatch, result.Failure);
    }

    [Theory]
    [InlineData("<34>Dec 16 10:00:00 host sshd[1]: Accepted publickey")] // syslog priority
    [InlineData("<")]
    [InlineData("<a>")] // <a without whitespace
    [InlineData("<abc> is not a tag we block")]
    [InlineData("a,b\n<html> later in the file is fine")]
    [InlineData("<= 5 items")]
    public async Task N8_text_with_harmless_leading_angle_brackets_is_accepted(string text)
    {
        var result = await ValidateAsync("app.log", Samples.Text(text));

        Assert.True(result.IsValid, $"{result.Failure}");
    }

    [Theory]
    [InlineData("x.G\u0130F")] // Turkish dotted capital I lower-cases to i
    [InlineData("x.\u0440ng")] // Cyrillic er
    [InlineData("x.pn\u0261")] // Latin small script g
    public async Task N8_extensions_with_non_ascii_characters_are_rejected(string name)
    {
        var content = name.EndsWith('F') ? Samples.Gif89a : Samples.Png;

        var result = await ValidateAsync(name, content);

        Assert.Equal(UploadFailure.TypeNotAllowed, result.Failure);
    }

    [Fact]
    public async Task N8_docx_that_is_a_plain_zip_is_rejected()
    {
        var result = await ValidateAsync("report.docx", Samples.PlainZip);

        Assert.Equal(UploadFailure.SignatureMismatch, result.Failure);
    }

    [Fact]
    public async Task N8_txt_starting_with_svg_is_rejected()
    {
        var result = await ValidateAsync("notes.txt", Samples.Text("<svg onload=alert(1)>"));

        Assert.Equal(UploadFailure.SignatureMismatch, result.Failure);
    }

    [Fact]
    public async Task N8_docx_with_more_than_1000_entries_is_rejected()
    {
        string[] names = ["[Content_Types].xml", "word/document.xml", .. Enumerable.Range(0, 1000).Select(i => $"word/media/{i}.xml")];

        var result = await ValidateAsync("big.docx", Samples.Zip(names));

        Assert.Equal(UploadFailure.SignatureMismatch, result.Failure);
    }

    [Fact]
    public async Task N8_docx_with_an_executable_prefix_is_rejected()
    {
        // A self-extracting archive: ZIP readers accept it, but it does not start with a ZIP local header.
        var result = await ValidateAsync("report.docx", [.. "MZ\u0090\0"u8, .. Samples.Docx]);

        Assert.Equal(UploadFailure.SignatureMismatch, result.Failure);
    }

    [Fact]
    public async Task N8_text_with_a_multibyte_character_across_read_buffers_is_accepted()
    {
        // 81920 is the validator's read buffer: put a 4-byte character across the boundary, and NUL-free UTF-8 throughout.
        var prefix = new string('a', 81918);
        var content = Samples.Text(prefix + "😀 end");

        var result = await ValidateAsync("long.txt", content);

        Assert.True(result.IsValid, $"{result.Failure}");
    }

    [Fact]
    public async Task N8_text_with_a_nul_byte_late_in_the_file_is_rejected()
    {
        var content = Samples.Text(new string('a', 500_000) + "\0");

        var result = await ValidateAsync("late.txt", content);

        Assert.Equal(UploadFailure.SignatureMismatch, result.Failure);
    }

    [Theory]
    [InlineData("empty.png")]
    [InlineData("empty.txt")]
    [InlineData("empty.docx")]
    public async Task N8_empty_file_is_rejected(string name)
    {
        Assert.Equal(UploadFailure.Empty, (await ValidateAsync(name, [])).Failure);
        Assert.Equal(UploadFailure.Empty, _validator.PreCheck(name, 0));
    }

    [Fact]
    public async Task N8_exactly_10_mb_passes()
    {
        Assert.Null(_validator.PreCheck("big.png", _tenMb));
        Assert.True((await ValidateAsync("big.png", Samples.Padded(Samples.Png, _tenMb))).IsValid);
        Assert.True((await ValidateAsync("big.txt", Encoding.ASCII.GetBytes(new string('a', (int)_tenMb)))).IsValid);
    }

    [Fact]
    public async Task N8_10_mb_plus_1_byte_fails_as_too_large()
    {
        Assert.Equal(UploadFailure.TooLarge, _validator.PreCheck("big.png", _tenMb + 1));
        Assert.Equal(UploadFailure.TooLarge, (await ValidateAsync("big.png", Samples.Padded(Samples.Png, _tenMb + 1))).Failure);
        Assert.Equal(UploadFailure.TooLarge, (await ValidateAsync("big.txt", Encoding.ASCII.GetBytes(new string('a', (int)_tenMb + 1)))).Failure);
    }

    [Fact]
    public async Task N8_the_actual_length_is_checked_not_only_the_declared_one()
    {
        // A client that declares 1 KB but sends more is judged on what arrived.
        Assert.Null(_validator.PreCheck("big.png", 1024));

        var result = await ValidateAsync("big.png", Samples.Padded(Samples.Png, _tenMb + 1));

        Assert.Equal(UploadFailure.TooLarge, result.Failure);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void N8_five_files_pass_and_six_fail(int count, bool allowed)
    {
        var failure = _validator.CheckCount(count);

        Assert.Equal(allowed ? null : UploadFailure.TooManyFiles, failure);
    }

    [Fact]
    public async Task N8_limits_are_configurable()
    {
        var validator = new UploadValidator(Options.Create(new UploadLimits { MaxFileBytes = 100, MaxFilesPerUpload = 2 }));
        using var content = new MemoryStream(Samples.Padded(Samples.Png, 101));

        Assert.Equal(UploadFailure.TooManyFiles, validator.CheckCount(3));
        Assert.Equal(UploadFailure.TooLarge, (await validator.ValidateAsync("a.png", content, Ct)).Failure);
    }

    [Fact]
    public void N8_defaults_are_10_mb_and_5_files()
    {
        var limits = new UploadLimits();

        Assert.Equal(_tenMb, limits.MaxFileBytes);
        Assert.Equal(5, limits.MaxFilesPerUpload);
    }

    [Fact]
    public async Task ValidateAsync_leaves_the_stream_at_the_start_for_saving()
    {
        using var content = new MemoryStream(Samples.Text("hello world"));
        content.Position = 3;

        var result = await _validator.ValidateAsync("a.txt", content, Ct);

        Assert.True(result.IsValid);
        Assert.Same(content, result.Upload.Content);
        Assert.Equal(0, content.Position);
        Assert.Equal(11, result.Upload.SizeBytes);
    }

    [Fact]
    public async Task ValidateAsync_requires_a_seekable_stream()
    {
        await using var content = new NonSeekableStream(Samples.Png);

        await Assert.ThrowsAsync<ArgumentException>(() => _validator.ValidateAsync("a.png", content, Ct));
    }

    [Fact]
    public async Task ValidateAsync_returns_the_sanitized_file_name()
    {
        var result = await ValidateAsync("C:\\Users\\me\\..\\evil\r\n.png", Samples.Png);

        Assert.True(result.IsValid);
        Assert.Equal("evil.png", result.FileName);
    }

    private static async Task<UploadValidationResult> ValidateAsync(string? name, byte[] content)
    {
        using var stream = new MemoryStream(content, writable: false);
        return await _validator.ValidateAsync(name, stream, Ct);
    }

    private sealed class NonSeekableStream(byte[] content) : MemoryStream(content)
    {
        public override bool CanSeek => false;
    }
}
