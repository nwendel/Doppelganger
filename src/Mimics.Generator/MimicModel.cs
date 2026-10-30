namespace Mimics.Generator;

internal sealed record MimicModel(
    string Key,
    EquatableArray<string> NameParts,
    EquatableArray<string> TypeOfExpressions,
    string? ClassSource,
    EquatableArray<DiagnosticInfo> Diagnostics);
