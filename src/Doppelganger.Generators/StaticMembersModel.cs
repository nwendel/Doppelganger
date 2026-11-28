namespace Doppelganger.Generators;

// Model for Templates/StaticMembers.scriban. With MockClass the members go on the generated mock class ClassName
// instead of on IStaticMembers<T>.
internal sealed record StaticMembersModel(string Namespace, string ClassName, string TypeName, string Type, EquatableList<object> Members, bool MockClass);
