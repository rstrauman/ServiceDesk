using ServiceDesk.Directory.Contracts;

namespace ServiceDesk.Directory.Domain;

/// <summary>
/// A support team (<c>directory.Teams</c>, DATABASE §3). Edited concurrently by admins, so it carries a
/// <see cref="RowVersion"/> (N-10). Never hard-deleted, only deactivated.
/// </summary>
internal sealed class Team
{
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 500;

    private Team(string name, string? description, DateTime createdAt)
    {
        Name = name;
        Description = description;
        IsActive = true;
        CreatedAt = createdAt;
    }

    public TeamId Id { get; private set; }

    /// <summary>Unique (the database enforces it).</summary>
    public string Name { get; private set; }

    public string? Description { get; private set; }

    public bool IsActive { get; private set; }

    public DateTime CreatedAt { get; private set; }

    /// <summary>SQL Server <c>rowversion</c>, the optimistic-concurrency token. Set by the database.</summary>
    public byte[] RowVersion { get; private set; } = [];

    public static Team Create(string name, string? description, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        return new Team(
            DomainText.Required(name, NameMaxLength, nameof(name)),
            DomainText.Optional(description, DescriptionMaxLength, nameof(description)),
            time.GetUtcNow().UtcDateTime);
    }
}
