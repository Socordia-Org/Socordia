using Socordia.CodeAnalysis.AST.Declarations;

namespace Socordia.CodeAnalysis.AST.Expressions;

// `(params) => expr` and `static (params) => expr`: an anonymous function with an expression body.
public class LambdaExpression : AstNode
{
    public LambdaExpression(IReadOnlyList<ParameterDeclaration> parameters, AstNode body, bool isStatic)
    {
        foreach (var parameter in parameters)
            Children.Add(parameter);

        Children.Add(body);

        Properties.Set(nameof(IsStatic), isStatic);
    }

    public IEnumerable<ParameterDeclaration> Parameters =>
        Children.Take(Children.Count - 1).Cast<ParameterDeclaration>();

    public AstNode Body => Children[^1];

    public bool IsStatic => Properties.GetOrDefault<bool>(nameof(IsStatic));
}
