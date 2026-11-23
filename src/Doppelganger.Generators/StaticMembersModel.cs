namespace Doppelganger.Generators;

/// <summary>
/// The model <c>Templates/StaticMembers.scriban</c> renders: one type's static members. <paramref name="TypeName"/>
/// names the type in a cref, and <paramref name="Members"/> holds <see cref="MethodModel"/> and
/// <see cref="PropertyModel"/> items. <paramref name="MockClass"/> renders them as the mock class
/// <paramref name="ClassName"/> generated for a static class, rather than as extension members on
/// <c>IStaticMembers&lt;T&gt;</c>.
/// </summary>
internal sealed record StaticMembersModel(string ClassName, string TypeName, string Type, IReadOnlyList<object> Members, bool MockClass);
