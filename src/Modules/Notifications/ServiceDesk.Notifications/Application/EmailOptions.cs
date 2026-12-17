using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ServiceDesk.Notifications.Domain;

namespace ServiceDesk.Notifications.Application;

/// <summary>Configuration section <c>Email</c> (ARCHITECTURE §3.2, B-013). Every interval is a configuration value (D-040).</summary>
internal sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>
    /// Runs the sender and retention jobs. Integration-test hosts turn them off, so a test host never touches the
    /// developer's database (TESTING §3).
    /// </summary>
    public bool JobsEnabled { get; set; } = true;

    /// <summary>The sender's fallback sweep (also run at startup); it also picks up due retries (D-040).</summary>
    public TimeSpan SweepInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Delivery attempts before a message is marked <c>Failed</c>.</summary>
    public int MaxAttempts { get; set; } = 6;

    /// <summary>
    /// The wait before each retry; the last one repeats. Unset means <see cref="EmailRetrySchedule.Default"/>.
    /// (A list default would be appended to by the configuration binder, so the default lives in the schedule.)
    /// </summary>
    public TimeSpan[]? RetryDelays { get; set; }

    /// <summary>Messages loaded per batch.</summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>How often the retention job runs (also once at startup).</summary>
    public TimeSpan RetentionInterval { get; set; } = TimeSpan.FromDays(1);

    /// <summary>Bodies of <c>Sent</c> messages older than this are nulled (DATABASE §6).</summary>
    public TimeSpan SentBodyRetention { get; set; } = TimeSpan.FromDays(30);

    public SmtpOptions Smtp { get; set; } = new();

    public EmailRetrySchedule RetrySchedule() =>
        RetryDelays is { Length: > 0 } delays ? new EmailRetrySchedule(delays) : EmailRetrySchedule.Default;
}

/// <summary>Configuration section <c>Email:Smtp</c>. <see cref="Password"/> belongs in user-secrets or the environment.</summary>
internal sealed class SmtpOptions
{
    public string? Host { get; set; }

    public int Port { get; set; } = 587;

    public SmtpSecurity Security { get; set; } = SmtpSecurity.StartTls;

    /// <summary>Optional: no authentication when unset.</summary>
    public string? User { get; set; }

    public string? Password { get; set; }

    /// <summary>The sender mailbox, e.g. <c>ServiceDesk &lt;noreply@example.com&gt;</c>.</summary>
    public string? From { get; set; }
}

/// <remarks>
/// The zero value is <see cref="StartTls"/>: a key present with a null value binds to the zero value, and that must
/// never be the insecure mode. (An empty string fails binding, so startup fails.)
/// </remarks>
internal enum SmtpSecurity
{
    /// <summary>Connect in plain text, then STARTTLS is required.</summary>
    StartTls,

    /// <summary>TLS from the first byte (usually port 465).</summary>
    SslOnConnect,

    /// <summary>Plain text. Development only (Mailpit on localhost, D-047).</summary>
    None,
}

/// <summary>
/// Validates <see cref="EmailOptions"/>, including the D-047 TLS guard: outside Development, SMTP must use
/// <see cref="SmtpSecurity.StartTls"/> or <see cref="SmtpSecurity.SslOnConnect"/>. Messages name the setting and the
/// environment only, never a host, user or password.
/// </summary>
internal sealed class EmailOptionsValidator(IHostEnvironment environment) : IValidateOptions<EmailOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();

        if (options.SweepInterval <= TimeSpan.Zero || options.RetentionInterval <= TimeSpan.Zero || options.SentBodyRetention <= TimeSpan.Zero)
        {
            failures.Add("Email: SweepInterval, RetentionInterval and SentBodyRetention must be positive.");
        }

        if (options.MaxAttempts < 1 || options.BatchSize < 1)
        {
            failures.Add("Email: MaxAttempts and BatchSize must be at least 1.");
        }

        if (options.RetryDelays is { } delays && delays.Any(d => d <= TimeSpan.Zero))
        {
            failures.Add("Email:RetryDelays must all be positive.");
        }

        if (options.Smtp.Port is < 1 or > 65535)
        {
            failures.Add("Email:Smtp:Port must be between 1 and 65535.");
        }

        if (!Enum.IsDefined(options.Smtp.Security))
        {
            failures.Add("Email:Smtp:Security must be None, StartTls or SslOnConnect.");
        }
        else if (!environment.IsDevelopment() && options.Smtp.Security is not (SmtpSecurity.StartTls or SmtpSecurity.SslOnConnect))
        {
            failures.Add(
                $"Email:Smtp:Security is {options.Smtp.Security}, which is only allowed in Development (environment: {environment.EnvironmentName}). "
                + "Use StartTls or SslOnConnect (D-047).");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
