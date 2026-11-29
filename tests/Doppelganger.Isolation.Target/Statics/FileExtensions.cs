namespace Doppelganger.Isolation.Target.Statics;

/// <summary>
/// C# 14 static extension members for a static class of the BCL, which its static mock can set up. The tests don't
/// import this namespace: only <see cref="Planner"/>, the code under test, calls them.
/// </summary>
public static class FileExtensions
{
    extension(File)
    {
        public static string ReadAllJson(string path) => File.ReadAllText(path);

        public static bool TryReadAllJson(string path, out string json)
        {
            json = File.ReadAllText(path);
            return true;
        }

        public static void WriteAllJson(string path, string json) => File.WriteAllText(path, json);
    }
}
