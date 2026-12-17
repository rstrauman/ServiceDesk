using ServiceDesk.Directory.Contracts;

namespace ServiceDesk.Directory.Domain;

/// <summary>A customer or the provider itself (<c>directory.Organizations</c>, DATABASE §3). Never hard-deleted, only deactivated.</summary>
internal sealed class Organization
{
    public const int NameMaxLength = 150;

    private Organization(string name, OrganizationType type, DateTime createdAt)
    {
        Name = name;
        Type = type;
        IsActive = true;
        CreatedAt = createdAt;
    }

    public OrganizationId Id { get; private set; }

    /// <summary>Unique (the database enforces it).</summary>
    public string Name { get; private set; }

    public OrganizationType Type { get; private set; }

    public bool IsActive { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public static Organization Create(string name, OrganizationType type, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown organization type.");
        }

        return new Organization(DomainText.Required(name, NameMaxLength, nameof(name)), type, time.GetUtcNow().UtcDateTime);
    }
}
