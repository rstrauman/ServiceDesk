using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using ServiceDesk.IntegrationTests.Http;
using ServiceDesk.SharedKernel.Files;

namespace ServiceDesk.IntegrationTests.Files;

/// <summary>
/// B-007 AC 4 and AC 5: the download helper end to end over a real socket (Kestrel), through the Host pipeline, from a
/// test-only endpoint. The stored file name comes from the query string, so hostile names reach the header code as-is.
/// </summary>
public sealed class FileDownloadHttpTests
{
    private static readonly byte[] _content = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("report.pdf", "report.pdf", "report.pdf")]
    [InlineData("q\"uo\"te.png", "q_uo_te.png", "q_uo_te.png")]
    [InlineData("a\r\nSet-Cookie: pwned=1\r\nX-Evil: 1.png", "aSet-Cookie: pwned=1X-Evil: 1.png", "aSet-Cookie: pwned=1X-Evil: 1.png")]
    [InlineData("../../etc/passwd", "passwd", "passwd")]
    [InlineData("..\\..\\boot.ini", "boot.ini", "boot.ini")]
    [InlineData("Grüße 日本 😀.txt", "Gr__e __ __.txt", "Grüße 日本 😀.txt")]
    [InlineData("x\"; filename=\"evil.html", "x_; filename=_evil.html", "x_; filename=_evil.html")]
    public async Task B007_download_sends_attachment_disposition_nosniff_stored_type_and_no_store(string storedName, string asciiName, string unicodeName)
    {
        await using var host = await StartAsync();

        using var response = await host.RawClient.GetAsync(new Uri($"/api/test/download?name={Uri.EscapeDataString(storedName)}", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(_content, await response.Content.ReadAsByteArrayAsync(Ct));

        var raw = Assert.Single(response.Content.Headers.GetValues("Content-Disposition"));
        Assert.StartsWith($"attachment; filename=\"{asciiName}\"; filename*=UTF-8''", raw, StringComparison.Ordinal);
        Assert.All(raw, c => Assert.InRange(c, ' ', '~'));

        var disposition = response.Content.Headers.ContentDisposition;
        Assert.NotNull(disposition);
        Assert.Equal("attachment", disposition.DispositionType);
        Assert.Equal(unicodeName, disposition.FileNameStar);
        Assert.Equal(2, disposition.Parameters.Count); // nothing smuggled in as an extra parameter

        Assert.Equal("image/png", response.Content.Headers.ContentType?.ToString());
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.DoesNotContain(response.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [], c => c.Contains("pwned", StringComparison.Ordinal));
        Assert.False(response.Headers.Contains("X-Evil"));
    }

    [Fact]
    public async Task B007_download_ignores_the_requested_content_type_and_uses_the_stored_one()
    {
        await using var host = await StartAsync();

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/test/download?name=a.pdf", UriKind.Relative));
        request.Headers.Accept.ParseAdd("text/html");
        using var response = await host.RawClient.SendAsync(request, Ct);

        Assert.Equal("image/png", response.Content.Headers.ContentType?.ToString());
    }

    private static Task<TestApiHost> StartAsync() =>
        TestApiHost.StartAsync(kestrel: true, mapExtra: api =>
            api.MapGet("/download", (string name) => new FileDownloadResult(new MemoryStream(_content), name, "image/png")));
}
