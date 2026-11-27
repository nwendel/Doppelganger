namespace Doppelganger.Generators;

/// <summary>
/// The model <c>Templates/Members.scriban</c> renders: one interface's members. Scriban reads the properties in snake_case.
/// <paramref name="InterfaceName"/> names the interface definition in a cref, and <paramref name="Construction"/>
/// describes the type arguments of a constructed interface. <paramref name="Members"/> holds <see cref="MethodModel"/>
/// and <see cref="PropertyModel"/> items. Only a class has <paramref name="Constructors"/>.
/// </summary>
internal sealed record MembersModel(
    string ClassName,
    string InterfaceName,
    string Construction,
    string TypeParameters,
    string InterfaceType,
    string Constraints,
    EquatableList<object> Members,
    EquatableList<CallbackModel> Callbacks,
    EquatableList<ConstructorModel> Constructors);
