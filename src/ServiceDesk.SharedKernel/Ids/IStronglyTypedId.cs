namespace ServiceDesk.SharedKernel.Ids;

/// <summary>
/// A strongly-typed ID (DATABASE §1): a <c>readonly record struct</c> wrapping one primitive key value, so a
/// <c>TeamId</c> can never be passed where an <c>OrganizationId</c> is expected. It is EF-free, so it can sit in a
/// module's <c>Contracts</c>. Map it with <c>ModelConfigurationBuilder.AddStronglyTypedId&lt;TId, TValue&gt;()</c>.
/// </summary>
/// <example>
/// <code>
/// public readonly record struct TeamId(int Value) : IStronglyTypedId&lt;TeamId, int&gt;
/// {
///     public static TeamId From(int value) =&gt; new(value);
/// }
/// </code>
/// </example>
public interface IStronglyTypedId<TSelf, TValue>
    where TSelf : struct, IStronglyTypedId<TSelf, TValue>
    where TValue : notnull
{
    TValue Value { get; }

    static abstract TSelf From(TValue value);
}
