namespace Doppelganger.Tests.Contracts;

public delegate bool TryResolve(string key, out int value, ref int attempts);
