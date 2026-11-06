namespace Doppelganger;

/// <summary>
/// A call of one constructor of the mocked class <typeparamref name="T"/> with its arguments, which a generated
/// <c>New</c> member of <see cref="IMockConstructors{T}"/> returns.
/// </summary>
public interface IConstructorCall<T> : IFluentInterface
    where T : class
{
}
