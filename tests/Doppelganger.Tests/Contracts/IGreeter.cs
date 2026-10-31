namespace Doppelganger.Tests.Contracts;

/// <summary>Mocked only through a generic helper, so its setup members come from that call.</summary>
public interface IGreeter
{
    string Greet(string name);
}
