namespace Socordia.CodeAnalysis.AST.Declarations;

// A member of a bitfield, e.g. DivideByZero = 0. The value must be a literal.
public class BitFieldMemberDeclaration : AstNode
{
    public BitFieldMemberDeclaration(string name, AstNode value)
    {
        Properties.Set(nameof(Name), name);
        Children.Add(value);
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));
    public AstNode Value => Children.First;
}
