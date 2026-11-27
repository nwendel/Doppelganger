namespace Doppelganger.Generators;

/// <summary>
/// An extension method or the getter of a C# 14 extension property, as <paramref name="Kind"/> says (method or property).
/// <paramref name="Delegate"/> is the delegate type, receiver first, that <paramref name="Method"/>, the static method
/// that implements it, converts to. <paramref name="Parameters"/> are those after the receiver; a property has none,
/// and its <paramref name="Type"/>. <paramref name="Result"/>, <paramref name="Callback"/> and
/// <paramref name="ResultKind"/> are as for <see cref="MethodModel"/>.
/// </summary>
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
    bool Oblivious);
