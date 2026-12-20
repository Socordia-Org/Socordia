using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

public class InterfaceDeclaration(string name, List<TypeName> inheritances, List<AstNode> members,
    List<MixinReference>? includes = null, List<string>? typeParameters = null,
    List<GenericConstraintClause>? genericConstraints = null, List<TypeName?>? typeParameterDefaults = null,
    List<TypeParameterVariance>? typeParameterVariances = null)
    : ClassDeclaration(name, null, inheritances, members, includes, null, typeParameters, genericConstraints,
        typeParameterDefaults, typeParameterVariances);