namespace Socordia.CodeAnalysis.AST.Expressions;

// The `self` receiver: the instance of the member being compiled, like C#'s `this`.
public class SelfExpression : AstNode
{
    public override string ToString() => "self";
}
