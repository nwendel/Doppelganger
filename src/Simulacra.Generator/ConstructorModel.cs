namespace Simulacra.Generator;

/// <summary>
/// A constructor of a class simulacrum, which calls one base constructor. <paramref name="Id"/> is the base constructor's
/// documentation comment ID as a C# string literal, <paramref name="Arguments"/> the arguments of the base call, and
/// <paramref name="Casts"/> the arguments the factory passes, read from the <c>SimulacrumConstructor</c>.
/// </summary>
internal sealed record ConstructorModel(string Id, string Parameters, string Arguments, string Casts);
