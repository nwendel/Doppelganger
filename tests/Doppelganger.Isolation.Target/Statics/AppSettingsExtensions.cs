namespace Doppelganger.Isolation.Target.Statics;

/// <summary>
/// Static extension members for one of the app's own static classes: a property and a void method.
/// </summary>
public static class AppSettingsExtensions
{
    extension(AppSettings)
    {
        public static string Theme => throw new InvalidOperationException("No theme configured");

        public static void Reset() => throw new InvalidOperationException("Settings can't be reset");
    }
}
