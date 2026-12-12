using System.Reflection;

namespace Simulacra.Isolation;

/// <summary>
/// Handles an intercepted call, by returning a result or by passing the call on with <paramref name="next"/>.
/// </summary>
/// <param name="called">The method that was called; for a generic method, the instantiation that was called.</param>
/// <param name="instance">The instance the method was called on, or null for a static method.</param>
/// <param name="arguments">
/// The arguments. By-reference arguments are given as the values they point to; what is left in their place when the
/// handler returns is assigned to the <c>ref</c> and <c>out</c> ones.
/// </param>
/// <param name="next">Passes the call, with the arguments given, on to the handler added before, or to the real method.</param>
/// <returns>The call's return value, or null for a <c>void</c> method.</returns>
public delegate object? InterceptionHandler(MethodInfo called, object? instance, object?[] arguments, Func<object?[], object?> next);
