namespace Simulacra.Generators;

// With isolation, a class also registers a null constructor, to create it without running one
internal sealed record RegisteredSimulacrumModel(string Name, string TypeOfs, bool IsClass, bool IsIsolated, bool IsHooked);
