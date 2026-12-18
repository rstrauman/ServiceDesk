using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Identity.Contracts;

/// <summary>What kind of account a user has (DATABASE §2). A requester holds no role and is never staff (D-009).</summary>
public enum UserKind
{
    Requester,
    Staff,
}

/// <summary>A user's display name, kind and active state, for rendering names next to tickets, comments and teams.</summary>
public sealed record UserSummary(UserId Id, string DisplayName, UserKind Kind, bool IsActive);
