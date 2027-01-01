namespace Socordia.Core.CompilerService.Templates;

// `$types { … }` - the body stands once per type argument of the variadic type parameter `Name`, `Separator` stands
// between the repetitions.
public sealed class TypeLoop(string name, string separator, Fragment[] body) : Fragment
{
    public string Name { get; } = name;
    public string Separator { get; } = separator;
    public Fragment[] Body { get; } = body;
}
