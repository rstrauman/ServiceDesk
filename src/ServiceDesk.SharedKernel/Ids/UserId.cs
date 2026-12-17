namespace ServiceDesk.SharedKernel.Ids;

/// <summary>
/// The ID of an <c>identity.Users</c> row (<c>uniqueidentifier</c>, DATABASE §1). It lives here, not in Identity's
/// Contracts, because every module stores user IDs (requesters, members, authors) as cross-module references
/// without a foreign key (D-021).
/// </summary>
public readonly record struct UserId(Guid Value) : IStronglyTypedId<UserId, Guid>
{
    public static UserId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
