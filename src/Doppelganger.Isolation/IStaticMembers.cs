namespace Doppelganger;

/// <summary>
/// The static members of <typeparamref name="T"/>, as the lambdas passed to <see cref="StaticMock{T}.Setup"/> and
/// <see cref="StaticMock{T}.Verify"/> see them. The members are generated for every type used as a
/// <see cref="StaticMock{T}"/>, with the type's own signatures, so arguments are plain values or matchers from
/// <see cref="Arguments"/>, and they mix freely.
/// </summary>
public interface IStaticMembers<T> : IFluentInterface
{
}
