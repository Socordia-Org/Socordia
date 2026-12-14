namespace Socordia.CodeAnalysis.AST.Statements;

// `import System.Text;` brings one namespace into the document. With a star, `import System.Text.*;`, the namespaces
// below it come in as well, so a document reaches the sub-namespaces without listing each one.
public class ImportStatement : Declaration
{
    public ImportStatement(AstNode expression, bool wildcard = false)
    {
        Children.Add(expression);
        Properties.Set(nameof(Wildcard), wildcard);
    }

    public AstNode Expression => Children.First;

    public bool Wildcard => Properties.GetOrDefault<bool>(nameof(Wildcard));
}