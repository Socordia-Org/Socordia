namespace Socordia.CodeAnalysis.AST.Expressions;

// `<[ ... ]>`: a quoted template of statements. Macros use it to build AST nodes from text.
public class QuasiQuote : AstNode
{
    public QuasiQuote(List<AstNode> body, string source)
    {
        foreach (var statement in body)
        {
            Children.Add(statement);
        }

        Properties.Set(nameof(Source), source);
    }

    public IEnumerable<AstNode> Body => Children.OfType<AstNode>();

    // The text between `<[` and `]>`, used to parse a fresh copy of the template for each expansion.
    public string Source => Properties.GetOrThrow<string>(nameof(Source));
}
