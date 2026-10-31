namespace Doppelganger.Tests.Contracts;

public interface IOverloads
{
    string this[int index] { get; }

    string this[string key] { get; }

    string Describe(string value);

    string Describe(object value);

    string Describe(int? value);

    string Describe<T>(T value);

    bool TryRead(string value);

    bool TryRead(out int value);

    bool TryRead(out string value);

    int Measure(int value);

    int Measure(in int value);

    void Swap(int value);

    void Swap(ref int value);
}
