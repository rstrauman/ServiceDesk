using System.Text;
using ServiceDesk.Notifications.Application;

namespace ServiceDesk.Notifications.Tests.Application;

/// <summary>B-013 AC 5: <c>LastError</c> never contains credentials and is at most 1000 characters (DATABASE §6).</summary>
public sealed class SmtpErrorTextTests
{
    private static readonly SmtpOptions _smtp = new() { User = "mailer@example.test", Password = "Smtp-Pa55-9c1e" };

    [Fact]
    public void Describe_redacts_the_password_and_user_in_plain_and_base64_form()
    {
        var plain = Convert.ToBase64String(Encoding.UTF8.GetBytes("\0mailer@example.test\0Smtp-Pa55-9c1e"));
        var error = new InvalidOperationException(
            $"535 auth failed for mailer@example.test with SMTP-PA55-9C1E",
            new IOException($"server said {plain} and {Convert.ToBase64String(Encoding.UTF8.GetBytes("Smtp-Pa55-9c1e"))}\r\nbye"));

        var text = SmtpErrorText.Describe(error, _smtp);

        Assert.DoesNotContain("Pa55", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("mailer@example.test", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(plain, text, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", text, StringComparison.Ordinal);
        Assert.Contains("System.InvalidOperationException: 535 auth failed for [redacted]", text, StringComparison.Ordinal);
        Assert.Contains(" <- System.IO.IOException: server said [redacted]", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Describe_truncates_to_1000_characters()
    {
        var text = SmtpErrorText.Describe(new InvalidOperationException(new string('x', 3000)), _smtp);

        Assert.Equal(1000, text.Length);
    }

    [Fact]
    public void TypeNames_lists_exception_types_only()
    {
        var text = SmtpErrorText.TypeNames(new InvalidOperationException("secret", new IOException("secret")));

        Assert.Equal("System.InvalidOperationException <- System.IO.IOException", text);
    }
}
