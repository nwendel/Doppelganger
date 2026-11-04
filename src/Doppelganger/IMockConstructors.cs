namespace Doppelganger;

/// <summary>
/// The constructors of a mocked class <typeparamref name="T"/>, as the lambda passed to
/// <see cref="Mock{T}(Func{IMockConstructors{T}, IConstructorCall{T}}, MockBehavior)"/> sees them: one <c>New</c> member
/// per accessible constructor, generated with the constructor's own parameters, such as <c>x => x.New("orders", 3)</c>.
/// </summary>
/// <remarks>
/// Not covariant, so the constructors of a base class are not offered for a mock of a class derived from it.
/// </remarks>
public interface IMockConstructors<T> : IFluentInterface
    where T : class
{
}
