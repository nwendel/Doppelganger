namespace Doppelganger.Tests.Contracts;

/// <summary>Mocked only with <c>new Mock&lt;T&gt;()</c>, so its simulacrum comes from those creations.</summary>
public interface ICreatedService
{
    string? Name();

    int Count();
}
