namespace Simulacra.Generators;

/// <summary>
/// A generated simulacrum class and the typeof expressions of the types it registers for. A class simulacrum registers
/// its factory method, which takes the constructor to call.
/// </summary>
internal sealed record RegisteredSimulacrumModel(string Name, string TypeOfs, bool IsClass);
