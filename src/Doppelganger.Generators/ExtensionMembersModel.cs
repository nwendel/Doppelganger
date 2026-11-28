namespace Doppelganger.Generators;

/// <summary>
/// The model <c>Templates/ExtensionMembers.scriban</c> renders: the extension methods and properties that apply to one
/// receiver type, as setup members on <c>IMockedExtensions&lt;TReceiver&gt;</c>. Scriban reads the properties in snake_case.
/// </summary>
internal sealed record ExtensionMembersModel(
    string ClassName,
    string ReceiverName,
    string Construction,
    string ReceiverType,
    EquatableList<ExtensionMemberModel> Members);
