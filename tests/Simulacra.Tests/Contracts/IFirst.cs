namespace Simulacra.Tests.Contracts;

// Same member signatures with different return types; only explicit implementations can satisfy both
public interface IFirst
{
    int Value { get; }

    int Get();
}
