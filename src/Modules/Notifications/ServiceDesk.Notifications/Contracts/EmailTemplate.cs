using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;

namespace ServiceDesk.Notifications.Contracts;

/// <summary>
/// The built-in email renderer (B-013): a subject, a plain-text body and an HTML body with <c>{{Name}}</c>
/// placeholders. No template engine, no logic. The template text is written by developers; the values are data.
/// <list type="bullet">
/// <item>HTML body: <b>every value is HTML-encoded</b>, so user content can't inject markup. Encoding does not
/// make a value a safe URL: only put application-built links in <c>href</c>.</item>
/// <item>Text body: values are inserted as they are.</item>
/// <item>Subject: values are inserted with line breaks replaced by spaces (a subject is one header line).</item>
/// </list>
/// A placeholder without a value fails rendering; extra values are ignored. A <see langword="null"/> value renders empty.
/// </summary>
public sealed partial class EmailTemplate
{
    public const int NameMaxLength = 50;

    private readonly string _subject;
    private readonly string _textBody;
    private readonly string _htmlBody;

    /// <param name="name">The template name stored with each message (ASCII, at most 50 characters), e.g. <c>PasswordReset</c>.</param>
    public EmailTemplate(string name, string subject, string textBody, string htmlBody)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(textBody);
        ArgumentException.ThrowIfNullOrWhiteSpace(htmlBody);
        if (name.Length > NameMaxLength || !Ascii.IsValid(name))
        {
            throw new ArgumentException($"A template name is ASCII and at most {NameMaxLength} characters.", nameof(name));
        }

        Name = name;
        (_subject, _textBody, _htmlBody) = (subject, textBody, htmlBody);
    }

    public string Name { get; }

    /// <exception cref="ArgumentException">A placeholder has no value.</exception>
    public RenderedEmail Render(IReadOnlyDictionary<string, string?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return new RenderedEmail(
            Name,
            Fill(_subject, values, v => v.ReplaceLineEndings(" ")),
            Fill(_textBody, values, v => v),
            Fill(_htmlBody, values, HtmlEncoder.Default.Encode));
    }

    private static string Fill(string template, IReadOnlyDictionary<string, string?> values, Func<string, string> encode) =>
        Placeholder().Replace(template, match =>
        {
            var key = match.Groups["name"].Value;
            return values.TryGetValue(key, out var value)
                ? encode(value ?? string.Empty)
                : throw new ArgumentException($"No value for placeholder '{key}'.", nameof(values));
        });

    [GeneratedRegex(@"\{\{(?<name>[A-Za-z][A-Za-z0-9]*)\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();
}

/// <summary>A rendered email. <see cref="ToString"/> never prints the bodies, which may carry a secret.</summary>
public sealed record RenderedEmail(string Template, string Subject, string TextBody, string HtmlBody)
{
    public override string ToString() => $"RenderedEmail {{ Template = {Template} }}";
}
