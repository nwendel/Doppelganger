namespace Doppelganger.Generators;

/// <summary>
/// The model <c>Templates/StaticMembers.scriban</c> renders: one type's static members. <paramref name="TypeName"/>
/// names the type in a cref, and <paramref name="Members"/> holds <see cref="MethodModel"/> and
/// <see cref="PropertyModel"/> items. <paramref name="MockClass"/> renders them as the part of the mock class
/// <paramref name="ClassName"/> generated for a static class that holds its setup members, rather than as extension
/// members on <c>IStaticMembers&lt;T&gt;</c>. <paramref name="Namespace"/> is empty for the global namespace.
/// </summary>
internal sealed record StaticMembersModel(string Namespace, string ClassName, string TypeName, string Type, EquatableList<object> Members, bool MockClass);
