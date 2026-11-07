namespace Doppelganger.Generator;

/// <summary>
/// The model <c>Templates/StaticMembers.scriban</c> renders: one type's static members. <paramref name="TypeName"/>
/// names the type in a cref, and <paramref name="Members"/> holds <see cref="MethodModel"/> and
/// <see cref="PropertyModel"/> items.
/// </summary>
internal sealed record StaticMembersModel(string ClassName, string TypeName, string Type, IReadOnlyList<object> Members);
