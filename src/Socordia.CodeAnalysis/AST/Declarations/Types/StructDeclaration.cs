using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

public class StructDeclaration(
    string name,
    TypeName? baseType,
    List<TypeName> inheritances,
    List<AstNode> members,
    List<MixinReference>? includes = null,
    List<ParameterDeclaration>? primaryParameters = null,
    List<string>? typeParameters = null,
    List<GenericConstraintClause>? genericConstraints = null,
    List<TypeName?>? typeParameterDefaults = null,
    List<TypeParameterVariance>? typeParameterVariances = null)
    : ClassDeclaration(name, baseType, inheritances, members, includes, primaryParameters, typeParameters,
        genericConstraints, typeParameterDefaults, typeParameterVariances);