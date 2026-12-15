using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST;

public class Signature : AstNode
{
    public Signature(AstNode name, AstNode? returnType, List<ParameterDeclaration> parameters, List<AstNode> generics,
        List<string>? typeParameters = null, List<GenericConstraintClause>? genericConstraints = null)
    {
        Children.Add(name);
        Children.Add(returnType);
        Children.Add(parameters);
        Properties.Set(nameof(TypeParameters), typeParameters ?? []);
        Properties.Set(nameof(GenericConstraints), genericConstraints ?? []);
    }

    public Identifier Name => (Identifier)Children[0];
    public TypeName? ReturnType => (TypeName)Children[1];
    public IEnumerable<ParameterDeclaration> Parameters => Children.OfType<ParameterDeclaration>();
    public List<string> TypeParameters => Properties.GetOrThrow<List<string>>(nameof(TypeParameters));
    public List<GenericConstraintClause> GenericConstraints =>
        Properties.GetOrThrow<List<GenericConstraintClause>>(nameof(GenericConstraints));
}