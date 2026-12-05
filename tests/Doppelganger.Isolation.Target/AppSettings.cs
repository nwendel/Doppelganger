namespace Doppelganger.Isolation.Target;

/// <summary>
/// A static class: it can't be a type argument, so StaticMock mocks it with Call and Set.
/// </summary>
public static class AppSettings
{
    public static bool ArchiveInvoices { get; set; }

    public static int LastInvoiceId { get; set; }

    public static bool TryRead(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? value) => throw new InvalidOperationException($"No setting {key}");

    public static T Read<T>(string key) => throw new InvalidOperationException($"No setting {key}");

    public static string Shout(this string text) => throw new InvalidOperationException($"Not shouting {text}");

    extension(string text)
    {
        public string Whispered => throw new InvalidOperationException($"Not whispering {text}");

        public static string Hushed(string value) => throw new InvalidOperationException($"Not hushing {value}");
    }
}
