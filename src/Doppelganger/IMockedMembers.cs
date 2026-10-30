namespace Doppelganger;

/// <summary>
/// The members of a mocked <typeparamref name="T"/>, as the lambdas passed to <see cref="Mock{T}.Setup"/> and
/// <see cref="Mock{T}.Verify"/> see them. The members are generated for every mocked interface, with an
/// <see cref="Arg{T}"/> for every parameter, so values and matchers mix freely.
/// </summary>
public interface IMockedMembers<out T> : IFluentInterface
    where T : class
{
}
