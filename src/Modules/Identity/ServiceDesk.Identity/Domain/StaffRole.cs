namespace ServiceDesk.Identity.Domain;

/// <summary>The staff roles (DATABASE §2, ROLES_PERMISSIONS). Requesters hold none. The names are the role names in <c>identity.Roles</c>.</summary>
internal enum StaffRole
{
    Agent,
    TeamLead,
    Admin,
}
