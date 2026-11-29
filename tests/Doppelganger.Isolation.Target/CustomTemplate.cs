namespace Doppelganger.Isolation.Target;

/// <summary>
/// Derives from <see cref="Template"/>: a setup for <see cref="Template"/> as type argument also matches it.
/// </summary>
public class CustomTemplate(string name) : Template(name);
