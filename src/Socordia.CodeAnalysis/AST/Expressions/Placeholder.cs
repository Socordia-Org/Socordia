namespace Socordia.CodeAnalysis.AST.Expressions;

// `$name` inside a quotation: replaced with the matching macro parameter or identifier during expansion.
public class Placeholder : AstNode
{
    public Placeholder(Identifier name)
    {
        Children.Add(name);
    }

    public Identifier Name => (Identifier)Children[0];
}
