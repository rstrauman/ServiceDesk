using Microsoft.AspNetCore.Http;
using ServiceDesk.SharedKernel.Files;

namespace ServiceDesk.SharedKernel.Tests.Files;

/// <summary>B-007 AC 4: the download helper's headers. End to end over HTTP in the integration tests.</summary>
public sealed class FileDownloadResultTests
{
    [Theory]
    [InlineData("report.pdf", "attachment; filename=\"report.pdf\"; filename*=UTF-8''report.pdf")]
    [InlineData("my report (v2).pdf", "attachment; filename=\"my report (v2).pdf\"; filename*=UTF-8''my%20report%20%28v2%29.pdf")]
    [InlineData("Grüße.txt", "attachment; filename=\"Gr__e.txt\"; filename*=UTF-8''Gr%C3%BC%C3%9Fe.txt")]
    [InlineData("a\"b.txt", "attachment; filename=\"a_b.txt\"; filename*=UTF-8''a_b.txt")]
    [InlineData("50%.txt", "attachment; filename=\"50_.txt\"; filename*=UTF-8''50%25.txt")]
    [InlineData("../../etc/passwd", "attachment; filename=\"passwd\"; filename*=UTF-8''passwd")]
    [InlineData("a\r\nSet-Cookie: x=1.txt", "attachment; filename=\"aSet-Cookie: x=1.txt\"; filename*=UTF-8''aSet-Cookie%3A%20x%3D1.txt")]
    [InlineData("", "attachment; filename=\"download\"; filename*=UTF-8''download")]
    [InlineData("..", "attachment; filename=\"download\"; filename*=UTF-8''download")]
    [InlineData(null, "attachment; filename=\"download\"; filename*=UTF-8''download")]
    public void ContentDisposition_is_attachment_with_safe_ascii_and_rfc5987_names(string? fileName, string expected) =>
        Assert.Equal(expected, FileDownloadResult.ContentDisposition(fileName));

    [Theory]
    [InlineData("\"\r\n\\/;=日本😀%\u0000.png")]
    [InlineData("x\"; filename=\"evil.html")]
    public void ContentDisposition_is_always_printable_ascii_with_exactly_two_quotes(string fileName)
    {
        var value = FileDownloadResult.ContentDisposition(fileName);

        Assert.All(value, c => Assert.InRange(c, ' ', '~'));
        Assert.Equal(2, value.Count(c => c == '"'));
        Assert.StartsWith("attachment; filename=\"", value, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("image/png", "image/png")]
    [InlineData("text/csv; charset=utf-8", "text/csv; charset=utf-8")]
    [InlineData("application/vnd.openxmlformats-officedocument.wordprocessingml.document", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [InlineData("text/html", "application/octet-stream")]
    [InlineData("image/svg+xml", "application/octet-stream")]
    [InlineData("application/javascript", "application/octet-stream")]
    [InlineData("image/png\r\nX-Evil: 1", "application/octet-stream")]
    public void Only_allowlisted_content_types_are_sent_and_anything_else_is_octet_stream(string stored, string sent) =>
        Assert.Equal(sent, new FileDownloadResult(Stream.Null, "a.bin", stored).ContentType);

    [Fact]
    public async Task ExecuteAsync_streams_the_file_with_download_headers_and_disposes_the_stream()
    {
        var context = new DefaultHttpContext();
        using var body = new MemoryStream();
        context.Response.Body = body;
        var content = new MemoryStream([1, 2, 3]);

        await new FileDownloadResult(content, "a.png", "image/png").ExecuteAsync(context);

        Assert.Equal(200, context.Response.StatusCode);
        Assert.Equal("image/png", context.Response.ContentType);
        Assert.Equal(3, context.Response.ContentLength);
        Assert.Equal("nosniff", context.Response.Headers.XContentTypeOptions.ToString());
        Assert.Equal("no-store", context.Response.Headers.CacheControl.ToString());
        Assert.Equal("attachment; filename=\"a.png\"; filename*=UTF-8''a.png", context.Response.Headers.ContentDisposition.ToString());
        Assert.Equal([1, 2, 3], body.ToArray());
        Assert.False(content.CanRead, "the stream is disposed");
    }
}
