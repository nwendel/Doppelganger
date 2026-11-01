namespace Doppelganger;

/// <summary>
/// The members of a mocked <typeparamref name="T"/>, as the lambdas passed to <see cref="Mock{T}.Setup"/> and
/// <see cref="Mock{T}.Verify"/> see them. The members are generated for every mocked interface with the interface's
/// own signatures, so arguments are plain values or matchers from <see cref="Arguments"/>, and they mix freely.
/// </summary>
public interface IMockedMembers<out T> : IFluentInterface
    where T : class
{
}
