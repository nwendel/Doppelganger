namespace Doppelganger.Tests.Contracts;

public interface IConsents
{
    void Save<T>(T template)
        where T : ConsentTemplate;

    bool Accepts<T>(T template)
        where T : ConsentTemplate;

    T? Get<T>()
        where T : ConsentTemplate;

    Task<T?> LoadAsync<T>()
        where T : ConsentTemplate;

    int Count<T>();
}
