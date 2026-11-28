namespace Doppelganger.Generators;

// Model for Templates/ExtensionMembers.scriban
internal sealed record ExtensionMembersModel(
    string ClassName,
    string ReceiverName,
    string Construction,
    string ReceiverType,
    EquatableList<ExtensionMemberModel> Members);
