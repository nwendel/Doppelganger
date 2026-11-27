namespace Doppelganger.Generators;

/// <summary>
/// The model <c>Templates/StaticClassMocks.scriban</c> renders: the mock classes of static classes, without their setup
/// members.
/// </summary>
internal sealed record StaticClassMocksModel(IReadOnlyList<StaticClassInfo> Classes);
