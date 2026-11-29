namespace Doppelganger.Generators;

// Kind is method or property. A method's Delegate is the delegate to its implementation; a property's Getter and Setter
// are those to the implementations of its accessors, null for one it hasn't. Type is a property's type. Callbacks are
// the delegates of a method with by-reference parameters.
internal sealed record StaticExtensionMemberModel(
    string Kind,
    string Name,
    string Member,
    EquatableList<ParameterModel> Parameters,
    string? Result,
    string Callback,
    string ResultKind,
    string Type,
    string? Delegate,
    string? Getter,
    string? Setter,
    bool Oblivious,
    EquatableList<CallbackModel> Callbacks);
