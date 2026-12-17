using System.Globalization;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Directory.Contracts;

/// <summary>The ID of a <c>directory.Teams</c> row.</summary>
public readonly record struct TeamId(int Value) : IStronglyTypedId<TeamId, int>
{
    public static TeamId From(int value) => new(value);

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>The ID of a <c>directory.Organizations</c> row.</summary>
public readonly record struct OrganizationId(int Value) : IStronglyTypedId<OrganizationId, int>
{
    public static OrganizationId From(int value) => new(value);

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
