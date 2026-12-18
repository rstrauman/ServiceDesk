namespace ServiceDesk.Identity.Domain;

/// <summary>The staff roles (DATABASE §2, ROLES_PERMISSIONS). Requesters hold none. The names are the role names in <c>identity.Roles</c>.</summary>
internal enum StaffRole
{
    Agent,
    TeamLead,
    Admin,
}

/// <summary>Role names as stored (<c>identity.Roles</c>, <c>Invitations.Roles</c>), parsed strictly.</summary>
internal static class StaffRoleNames
{
    private static readonly Dictionary<string, StaffRole> _byName =
        Enum.GetValues<StaffRole>().ToDictionary(r => r.ToString(), StringComparer.Ordinal);

    /// <summary>
    /// The role with exactly this name. Unlike <see cref="Enum.Parse{TEnum}(string)"/>, it rejects numbers ("2"),
    /// other casing and combinations.
    /// </summary>
    public static StaffRole Parse(string name) =>
        _byName.TryGetValue(name, out var role) ? role : throw new FormatException("Not a staff role name.");
}
