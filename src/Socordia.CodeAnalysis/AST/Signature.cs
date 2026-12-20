using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST;

public class Signature : AstNode
{
    public Signature(AstNode name, AstNode? returnType, List<ParameterDeclaration> parameters, List<AstNode> generics,
        List<string>? typeParameters = null, List<GenericConstraintClause>? genericConstraints = null,
        List<TypeName?>? typeParameterDefaults = null, List<TypeParameterVariance>? typeParameterVariances = null)
    {
        Children.Add(name);
        Children.Add(returnType);
        Children.Add(parameters);
        Properties.Set(nameof(TypeParameters), typeParameters ?? []);
        Properties.Set(nameof(GenericConstraints), genericConstraints ?? []);
        Properties.Set(nameof(TypeParameterDefaults), typeParameterDefaults ?? []);
        Properties.Set(nameof(TypeParameterVariances), typeParameterVariances ?? []);
    }

    public Identifier Name => (Identifier)Children[0];
    public TypeName? ReturnType => (TypeName)Children[1];
    public IEnumerable<ParameterDeclaration> Parameters =>
        Children.OfType<ParameterDeclaration>().Where(parameter => parameter is not MemberLoopParameter);
    public List<string> TypeParameters => Properties.GetOrThrow<List<string>>(nameof(TypeParameters));
    public List<GenericConstraintClause> GenericConstraints =>
        Properties.GetOrThrow<List<GenericConstraintClause>>(nameof(GenericConstraints));

    // The default type of each type parameter, aligned with TypeParameters; null where none is written.
    public List<TypeName?> TypeParameterDefaults =>
        Properties.GetOrDefault<List<TypeName?>>(nameof(TypeParameterDefaults)) ?? [];

    public List<TypeParameterVariance> TypeParameterVariances =>
        Properties.GetOrDefault<List<TypeParameterVariance>>(nameof(TypeParameterVariances)) ?? [];
}