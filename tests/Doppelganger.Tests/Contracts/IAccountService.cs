namespace Doppelganger.Tests.Contracts;

public interface IAccountService
{
    bool Authenticate(params string[] names);

    string Format(string template, params object?[] values);

    Task<string?> FindAsync(string? name, CancellationToken cancellationToken = default);

    int Page(string query, int size = 10, string? sort = null);

    int DeleteByForm(string form, int version = 1, params int[] ids);

    int Count(params IEnumerable<string> items);
}
