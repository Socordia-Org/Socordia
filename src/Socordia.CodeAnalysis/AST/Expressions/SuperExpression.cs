namespace Socordia.CodeAnalysis.AST.Expressions;

// The `super` receiver: access to a member of the base class, like C#'s `base`.
public class SuperExpression : AstNode
{
    public override string ToString() => "super";
}
