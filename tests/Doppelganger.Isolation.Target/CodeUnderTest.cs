namespace Doppelganger.Isolation.Target;

/// <summary>
/// Code under test that makes the calls a test would otherwise make itself. Static and extension mocks only answer the
/// calls of the code under test, the projects the test project references, so a call written in the test runs the real
/// code.
/// </summary>
public static class CodeUnderTest
{
    public static DateTime UtcNow() => DateTime.UtcNow;

    public static DateTime Today() => DateTime.Today;

    public static T Parse<T>(string text) => ExchangeRates.Parse<T>(text);

    public static T Convert<T>(decimal amount) => ExchangeRates.Convert<T>(amount);

    public static bool Publish<T>(T template)
        where T : Template
        => ExchangeRates.Publish(template);

    public static T Read<T>(string key) => AppSettings.Read<T>(key);

    public static bool TryParse(string text, out int value) => int.TryParse(text, out value);

    public static bool TryParseVersion(string text, out Version? version) => Version.TryParse(text, out version);

    public static bool Any<T>(IEnumerable<T> source) => source.Any();

    public static bool Any<T>(IEnumerable<T> source, Func<T, bool> predicate) => source.Any(predicate);

    public static bool Contains<T>(IEnumerable<T> source, T value) => source.Contains(value);

    public static T ElementAt<T>(IEnumerable<T> source, int index) => source.ElementAt(index);

    public static T First<T>(IEnumerable<T> source) => source.First();

    public static int Count<T>(IEnumerable<T> source) => source.Count();

    public static int Sum(IEnumerable<int> source) => source.Sum();

    public static bool TryGetNonEnumeratedCount<T>(IEnumerable<T> source, out int count) => source.TryGetNonEnumeratedCount(out count);

    public static string Inspect(object value) => value.Inspect();
}
