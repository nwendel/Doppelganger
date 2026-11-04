namespace Simulacra.Generator;

internal sealed record SimulacrumModel(
    string Key,
    EquatableArray<string> NameParts,
    EquatableArray<string> TypeOfExpressions,
    string? ClassSource,
    EquatableArray<DiagnosticInfo> Diagnostics,
    bool IsClass = false);
