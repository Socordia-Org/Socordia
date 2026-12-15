using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Expressions;

public class CallExpression : AstNode
{
    public CallExpression(Identifier callee, List<AstNode> arguments, List<TypeName>? typeArguments = null)
    {
        Children.Add(callee);

        // An argument that could not be parsed was reported already and stands in as nothing; adding it would throw.
        Children.Add(arguments.Where(argument => argument is not null).ToList());
        Properties.Set(nameof(TypeArguments), typeArguments ?? []);
    }

    public Identifier Callee => (Identifier)Children[0];
    public IEnumerable<AstNode> Arguments => Children.Skip(1);
    public List<TypeName> TypeArguments => Properties.GetOrThrow<List<TypeName>>(nameof(TypeArguments));
}