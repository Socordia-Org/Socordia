using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.CodeAnalysis.AST.Declarations;

// `macro name(params) { body }`. Shaped like a function: a signature and a block body.
public class MacroDeclaration : Declaration
{
    public MacroDeclaration(Signature signature, Block body)
    {
        Children.Add(signature);
        Children.Add(body);
    }

    public Signature Signature => (Signature)Children[0];
    public Block Body => (Block)Children[1];
}