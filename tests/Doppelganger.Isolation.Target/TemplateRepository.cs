namespace Doppelganger.Isolation.Target;

/// <summary>
/// Inherits its non-virtual members from <see cref="Repository{T}"/> of <see cref="Template"/>.
/// </summary>
public class TemplateRepository : Repository<Template>
{
    public TemplateRepository(string table)
        : base(table)
    {
    }
}
