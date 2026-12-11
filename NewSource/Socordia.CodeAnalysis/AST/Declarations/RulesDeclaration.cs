using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.CodeAnalysis.AST.Declarations;

// `rules for <unit> { ... }`. Each rule is a `to` or `from` conversion function.
public class RulesDeclaration : Declaration
{
    public RulesDeclaration(AstNode target, List<ConversionRule> rules)
    {
        Children.Add(target);

        foreach (var rule in rules)
        {
            Children.Add(rule);
        }
    }

    public AstNode Target => Children[0];
    public IEnumerable<ConversionRule> Rules => Children.OfType<ConversionRule>();
}