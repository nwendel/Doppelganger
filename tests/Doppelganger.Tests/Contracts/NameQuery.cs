namespace Doppelganger.Tests.Contracts;

public sealed record NameQuery(int Id) : IQuery<string>;
