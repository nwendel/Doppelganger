namespace Doppelganger;

/// <summary>
/// A property that can be set. <see cref="Set"/> sets up or verifies its setter.
/// </summary>
public interface IPropertySetter<TValue> : IFluentInterface
{
    IVoidSetup<Action<TValue>, Func<TValue, Exception>> Set(TValue value);
}
