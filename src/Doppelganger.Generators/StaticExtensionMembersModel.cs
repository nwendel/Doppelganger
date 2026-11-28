namespace Doppelganger.Generators;

// Model for Templates/StaticExtensionMembers.scriban. Receiver is the type argument of IMockedStaticExtensions<T>: the
// type, or for a static class its mock class's Members.
internal sealed record StaticExtensionMembersModel(
    string ClassName,
    string TypeName,
    string Receiver,
    EquatableList<StaticExtensionMemberModel> Members);
