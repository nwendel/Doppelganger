namespace Doppelganger.Generators;

// Model for Templates/StaticClassMocks.scriban, without the setup members
internal sealed record StaticClassMocksModel(IReadOnlyList<StaticClassInfo> Classes);
