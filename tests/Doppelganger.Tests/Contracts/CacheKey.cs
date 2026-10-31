namespace Doppelganger.Tests.Contracts;

public readonly record struct CacheKey(string Value)
{
    public static implicit operator CacheKey(string value) => new(value);
}
