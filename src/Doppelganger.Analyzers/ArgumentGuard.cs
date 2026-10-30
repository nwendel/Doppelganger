namespace Doppelganger.Analyzers;

internal static class ArgumentGuard
{
    public static void ThrowIfNull(object? argument, string paramName)
    {
        if (argument is null)
        {
            throw new ArgumentNullException(paramName);
        }
    }
}
