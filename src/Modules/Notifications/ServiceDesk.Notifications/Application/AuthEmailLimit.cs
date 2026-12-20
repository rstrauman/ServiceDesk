using ServiceDesk.Notifications.Contracts;

namespace ServiceDesk.Notifications.Application;

/// <summary>
/// D-055: at most <see cref="MaxPerWindow"/> self-service auth emails per recipient address per rolling
/// <see cref="Window"/>, so the anonymous endpoints can't be used to flood an inbox. Invitations are sent by an admin
/// and are not capped.
/// </summary>
internal static class AuthEmailLimit
{
    public const int MaxPerWindow = 3;

    public static readonly TimeSpan Window = TimeSpan.FromHours(1);

    public static readonly IReadOnlySet<AuthEmailKind> CappedKinds =
        new HashSet<AuthEmailKind> { AuthEmailKind.VerifyEmail, AuthEmailKind.AccountAlreadyExists, AuthEmailKind.PasswordReset };

    /// <summary>The stored template names of <see cref="CappedKinds"/>.</summary>
    public static readonly IReadOnlyCollection<string> CappedTemplates = [.. CappedKinds.Select(k => k.ToString()).Order(StringComparer.Ordinal)];
}
