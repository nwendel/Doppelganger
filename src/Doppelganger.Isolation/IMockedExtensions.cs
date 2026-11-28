namespace Doppelganger;

/// <summary>
/// The extension methods that apply to a mocked <typeparamref name="T"/>, as the lambdas passed to a mock's
/// <c>SetupExtension</c> and <c>VerifyExtension</c> see them. The members are generated once the project calls one of
/// those for the mocked type: every extension method of the referenced assemblies that applies to it, no <c>using</c>
/// needed, with the extension method's own signature after its receiver, so arguments are plain values or matchers from
/// <see cref="Arguments"/>.
/// </summary>
public interface IMockedExtensions<out T> : IFluentInterface
    where T : class
{
}
