namespace Doppelganger.Generators;

// Model for Templates/Members.scriban. InterfaceName is for crefs; Construction describes the type arguments of a
// constructed interface. Only classes have Constructors.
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
