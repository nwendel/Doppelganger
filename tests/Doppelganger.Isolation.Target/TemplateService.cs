namespace Doppelganger.Isolation.Target;

/// <summary>
/// Code under test that calls statics of static classes directly: the file system, and the app's settings.
/// </summary>
public class TemplateService(string folder)
{
    public string Load(string name) => File.ReadAllText(Path.Combine(folder, name));

    public async Task<string> LoadAsync(string name) => await File.ReadAllTextAsync(Path.Combine(folder, name)).ConfigureAwait(false);

    public bool Exists(string name) => File.Exists(Path.Combine(folder, name));

    public void Archive(int id, string text)
    {
        AppSettings.LastInvoiceId = id;
        if (AppSettings.ArchiveInvoices)
        {
            File.WriteAllText(Path.Combine(folder, $"{id}.txt"), text);
        }
    }

    public void Remove(string name) => File.Delete(Path.Combine(folder, name));

    public string Title(string name) => name.Shout();

    public string Subtitle(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Whispered;
    }

    public string Footer(string name) => string.Hushed(name);
}
