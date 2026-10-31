namespace Doppelganger.Tests.Contracts;

public interface IRealWorld
{
    T GetValue<T>(SettingDefinition<T> definition);

    string Save(User user);

    string Save(StaffUser user);

    bool Accept(IDisposable resource);

    string Read(CacheKey key, int version = 1);

    bool Assign(Document document, User user);

    string? FindName(int id);

    int? FindAge(int id);

    User? FindUser(int id);

    Task<string?> LookUpNameAsync(int id);

    bool TryGet(string key, out string? value);

    void Update(ref int counter, in int step);

    IReadOnlyList<User> Users();

    Task<List<string>> NamesAsync();

    ValueTask<IDictionary<string, int>> CountsAsync();
}
