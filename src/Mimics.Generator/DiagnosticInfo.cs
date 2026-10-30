using Microsoft.CodeAnalysis;

namespace Mimics.Generator;

/// <summary>
/// A diagnostic captured in a generator model, reported when sources are produced.
/// </summary>
internal sealed record DiagnosticInfo(DiagnosticDescriptor Descriptor, Location? Location, EquatableArray<string> Arguments)
{
    public Diagnostic ToDiagnostic() => Diagnostic.Create(Descriptor, Location, Arguments.Items.ToArray<object>());
}
