namespace Socordia.Core.CompilerService.Templates;

// `$let name = $quote { … };` or `$const name = $quote { … };` - the body is inserted wherever `$splice(name)` stands.
public sealed class QuoteBinding(string name, bool isConst, Fragment[] body) : Fragment
{
    public string Name { get; } = name;
    public bool IsConst { get; } = isConst;
    public Fragment[] Body { get; } = body;
}
