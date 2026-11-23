namespace Simulacra.Generators;

/// <summary>
/// A ref or out parameter, read back from the argument at <paramref name="Index"/>.
/// </summary>
internal sealed record OutputModel(string Name, string Type, int Index);
