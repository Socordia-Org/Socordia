using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Expressions;

public class SizeOfExpression : AstNode
{
    public SizeOfExpression(TypeName type)
    {
        Properties.Set(nameof(Type), type);
        Children.Add(type);
    }

    public TypeName Type => Properties.GetOrThrow<TypeName>(nameof(Type));
}