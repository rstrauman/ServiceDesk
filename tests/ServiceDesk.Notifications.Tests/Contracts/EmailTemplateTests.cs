using ServiceDesk.Notifications.Contracts;

namespace ServiceDesk.Notifications.Tests.Contracts;

/// <summary>B-013 AC 4: the built-in renderer HTML-encodes every value in the HTML body.</summary>
public sealed class EmailTemplateTests
{
    private const string _hostile = "<script>alert('x')</script> & \"quoted\" <b>bold</b>";

    private static readonly EmailTemplate _template = new(
        "AgentReplied",
        "Re: {{Title}}",
        "Hello {{Name}},\n{{Body}}\n",
        "<p>Hello {{Name}},</p><blockquote>{{Body}}</blockquote><a href=\"{{Link}}\">Open</a>");

    [Fact]
    public void Render_html_encodes_every_value_in_the_html_body()
    {
        var email = _template.Render(new Dictionary<string, string?>
        {
            ["Title"] = "Printer",
            ["Name"] = _hostile,
            ["Body"] = _hostile,
            ["Link"] = "https://sd.example.test/t/1?a=1&b=\"2\"",
        });

        Assert.DoesNotContain("<script>", email.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>", email.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("'x'", email.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("\"quoted\"", email.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", email.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("&amp;", email.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("href=\"https://sd.example.test/t/1?a=1&amp;b=&quot;2&quot;\"", email.HtmlBody, StringComparison.Ordinal);
        Assert.StartsWith("<p>Hello ", email.HtmlBody, StringComparison.Ordinal); // The template's own markup is kept.
    }

    [Fact]
    public void Render_inserts_values_as_they_are_in_the_text_body_and_on_one_line_in_the_subject()
    {
        var email = _template.Render(new Dictionary<string, string?> { ["Title"] = "Line1\r\nBcc: eve@example.test", ["Name"] = "Ada & Bob", ["Body"] = _hostile, ["Link"] = "x" });

        Assert.Equal("AgentReplied", email.Template);
        Assert.Equal("Re: Line1 Bcc: eve@example.test", email.Subject);
        Assert.Equal($"Hello Ada & Bob,\n{_hostile}\n", email.TextBody);
    }

    [Fact]
    public void Render_fails_for_a_missing_value_and_renders_null_as_empty()
    {
        Assert.Throws<ArgumentException>(() => _template.Render(new Dictionary<string, string?> { ["Title"] = "t" }));

        var email = _template.Render(new Dictionary<string, string?> { ["Title"] = "t", ["Name"] = null, ["Body"] = null, ["Link"] = null, ["Extra"] = "ignored" });

        Assert.Equal("Hello ,\n\n", email.TextBody);
    }

    [Fact]
    public void ToString_never_prints_the_bodies()
    {
        var email = _template.Render(new Dictionary<string, string?> { ["Title"] = "t", ["Name"] = "n", ["Body"] = "token-123", ["Link"] = "l" });
        var auth = AuthEmail.From("ada@example.test", AuthEmailKind.PasswordReset, email);

        Assert.DoesNotContain("token-123", email.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("token-123", auth.ToString(), StringComparison.Ordinal);
        Assert.True(auth.ContainsSecret);
    }

    [Fact]
    public void Template_name_is_ascii_and_at_most_50_characters()
    {
        Assert.Throws<ArgumentException>(() => new EmailTemplate(new string('a', 51), "s", "t", "h"));
        Assert.Throws<ArgumentException>(() => new EmailTemplate("Réponse", "s", "t", "h"));
        Assert.Throws<ArgumentException>(() => new EmailTemplate("Name", "s", "t", " "));
    }
}
