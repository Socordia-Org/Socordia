using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Expressions;

// `stackalloc T[count]`: a block of `count` elements of type `T` on the stack, whose first element the value points to.
public class StackAllocExpression : AstNode
{
    public StackAllocExpression(TypeName elementType, AstNode count, bool mutable)
    {
        Properties.Set(nameof(ElementType), elementType);
        Properties.Set(nameof(Mutable), mutable);
        Children.Add(elementType);
        Children.Add(count);
    }

    public TypeName ElementType => Properties.GetOrThrow<TypeName>(nameof(ElementType));
    public AstNode Count => Children[1];

    // Whether the elements can be written, which `stackalloc mut` makes true.
    public bool Mutable => Properties.GetOrDefault<bool>(nameof(Mutable));
}
