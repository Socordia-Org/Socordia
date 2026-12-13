namespace Socordia.CodeAnalysis.AST.Expressions;

public class CallExpression : AstNode
{
    public CallExpression(Identifier callee, List<AstNode> arguments)
    {
        Children.Add(callee);

        // An argument that could not be parsed was reported already and stands in as nothing; adding it would throw.
        Children.Add(arguments.Where(argument => argument is not null).ToList());
    }

    public Identifier Callee => (Identifier)Children[0];
    public IEnumerable<AstNode> Arguments => Children.Skip(1);
}