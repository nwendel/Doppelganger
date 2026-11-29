namespace Doppelganger.Generators;

// Kind is method or property (C# 14 extension property getter). Delegate is the delegate type, receiver first, that
// Method converts to. Parameters exclude the receiver. Callbacks are the delegates of a method with by-reference
// parameters.
internal sealed record ExtensionMemberModel(
    string Kind,
    string Name,
    string Member,
    EquatableList<ParameterModel> Parameters,
    string? Result,
    string Callback,
    string ResultKind,
    string Type,
    string Delegate,
    string Method,
    bool Oblivious,
    EquatableList<CallbackModel> Callbacks);
