namespace Simulacra.Generators;

/// <summary>
/// The model <c>Templates/Registration.scriban</c> renders.
/// </summary>
internal sealed record RegistrationModel(IReadOnlyList<RegisteredSimulacrumModel> Simulacra);
