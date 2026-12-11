using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.CodeAnalysis.AST.Declarations;

// `rules for <unit> { ... }`. Each rule is a `to` or `from` conversion function.
public class RulesDeclaration : Declaration
{
    public RulesDeclaration(AstNode target, List<ConversionRule> rules)
    {
        Properties.Set(nameof(Target), target);

        foreach (var rule in rules)
        {
            Children.Add(rule);
        }
    }

    public AstNode Target => Properties.GetOrThrow<AstNode>(nameof(Target));
    public IEnumerable<ConversionRule> Rules => Children.OfType<ConversionRule>();
}

// `to <source>(x: <target>): <source> { ... }` or `from <source>(x: <source>): <target> { ... }`.
public class ConversionRule : AstNode
{
    public ConversionRule(bool isTo, Signature signature, Block body)
    {
        Properties.Set(nameof(IsTo), isTo);
        Children.Add(signature);
        Children.Add(body);
    }

    public bool IsTo => Properties.GetOrThrow<bool>(nameof(IsTo));
    public Signature Signature => (Signature)Children[0];
    public Block Body => (Block)Children[1];
}