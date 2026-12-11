using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Expressions;

// `<expression> as <type>`. The result has the given type.
public class CastExpression : AstNode
{
    public CastExpression(AstNode value, TypeName type)
    {
        Children.Add(value);
        Children.Add(type);
    }

    public AstNode Value => Children[0];
    public TypeName Type => (TypeName)Children[1];
}
