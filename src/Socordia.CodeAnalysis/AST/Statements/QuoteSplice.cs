namespace Socordia.CodeAnalysis.AST.Statements;

// `$splice($name)` in the body of a mixin: the members or statements of the quoted fragment stand here. It is an
// EmptyNode for every stage that does not know mixins, so the declaration compiles as it did when the parser skipped
// the placeholder.
public class QuoteSplice : EmptyNode
{
    public QuoteSplice(string name)
    {
        Properties.Set(nameof(Name), name);
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));
}
