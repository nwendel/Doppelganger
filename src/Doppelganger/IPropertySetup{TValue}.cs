namespace Doppelganger;

/// <summary>
/// A property with a getter and a setter: the getter is set up like a method, and <see cref="IPropertySetter{TValue}.Set"/>
/// sets up the setter.
/// </summary>
public interface IPropertySetup<TValue> : ISetup<TValue, Func<TValue>, Action, Func<Exception>>, IPropertySetter<TValue>
{
}
