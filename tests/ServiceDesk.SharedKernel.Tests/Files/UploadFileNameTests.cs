using ServiceDesk.SharedKernel.Files;

namespace ServiceDesk.SharedKernel.Tests.Files;

/// <summary>B-007 AC 3: the file name is metadata only — path stripped, control characters removed, at most 255 characters.</summary>
public sealed class UploadFileNameTests
{
    [Theory]
    [InlineData("report.pdf", "report.pdf")]
    [InlineData("../../etc/passwd.txt", "passwd.txt")]
    [InlineData("..\\..\\Windows\\win.ini.txt", "win.ini.txt")]
    [InlineData("C:\\Users\\me\\Desktop\\shot.png", "shot.png")]
    [InlineData("/var/tmp/a.log", "a.log")]
    [InlineData("dir/", "")]
    [InlineData("a\r\nContent-Type: text.txt", "aContent-Type: text.txt")]
    [InlineData("a\r\nContent-Type: text/html.txt", "html.txt")]
    [InlineData("a\0b\u0007c.txt", "abc.txt")]
    [InlineData("invoice\u202Efdp.exe", "invoicefdp.exe")]
    [InlineData("line\u2028sep\u2029para.txt", "lineseppara.txt")]
    [InlineData("  spaced name.csv  ", "spaced name.csv")]
    [InlineData("Grüße 日本.txt", "Grüße 日本.txt")]
    [InlineData(null, "")]
    public void Sanitize_strips_path_and_control_characters(string? input, string expected) =>
        Assert.Equal(expected, UploadFileName.Sanitize(input));

    [Fact]
    public void Sanitize_truncates_to_255_characters_keeping_the_extension()
    {
        var name = UploadFileName.Sanitize(new string('a', 400) + ".docx");

        Assert.Equal(255, name.Length);
        Assert.EndsWith("a.docx", name, StringComparison.Ordinal);
    }

    [Fact]
    public void Sanitize_never_splits_a_surrogate_pair()
    {
        var name = UploadFileName.Sanitize(new string('a', 249) + string.Concat(Enumerable.Repeat("😀", 10)) + ".txt");

        Assert.True(name.Length <= 255);
        Assert.False(char.IsHighSurrogate(name[^5]), "a lone high surrogate precedes the extension");
        Assert.EndsWith(".txt", name, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a.PNG", "png")]
    [InlineData("a.tar.gz", "gz")]
    [InlineData("noext", "")]
    [InlineData("trailing.", "")]
    [InlineData("x.G\u0130F", "")]
    [InlineData("x.\u0440ng", "")]
    public void ExtensionOf_is_the_lower_case_last_extension(string name, string expected) =>
        Assert.Equal(expected, UploadFileName.ExtensionOf(name));
}
