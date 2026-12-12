using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.CodeAnalysis.AST.Declarations;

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