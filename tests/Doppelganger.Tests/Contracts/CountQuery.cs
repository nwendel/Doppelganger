namespace Doppelganger.Tests.Contracts;

public sealed record CountQuery(string Name) : IQuery<int>;
