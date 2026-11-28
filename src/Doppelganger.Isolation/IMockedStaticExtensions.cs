namespace Doppelganger;

/// <summary>
/// The static extension members declared for <typeparamref name="T"/>, such as those of a C# 14
/// <c>extension(DateTime) { public static DateTime Tomorrow ... }</c> block, as the lambdas passed to a static mock's
/// <c>SetupExtension</c> and <c>VerifyExtension</c> see them. For a generated static class mock, such as
/// <c>FileStaticMock</c>, <typeparamref name="T"/> is its nested <c>Members</c> class. The members are generated once
/// the project calls one of those for the type: every static extension member of the referenced assemblies declared
/// for exactly that type, no <c>using</c> needed, with its own signature, so arguments are plain values or matchers from
/// <see cref="Arguments"/>, and they mix freely.
/// </summary>
public interface IMockedStaticExtensions<T> : IFluentInterface
{
}
