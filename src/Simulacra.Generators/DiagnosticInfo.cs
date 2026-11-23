using Microsoft.CodeAnalysis;

namespace Simulacra.Generators;

/// <summary>
/// A diagnostic captured in a generator model, reported when sources are produced.
/// </summary>
internal sealed record DiagnosticInfo(DiagnosticDescriptor Descriptor, Location? Location, EquatableArray<string> Arguments)
{
    public Diagnostic ToDiagnostic() => Diagnostic.Create(Descriptor, Location, Arguments.Items.ToArray<object>());
}
