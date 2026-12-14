using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

public class StructDeclaration(
    string name,
    TypeName? baseType,
    List<TypeName> inheritances,
    List<AstNode> members,
    List<MixinReference>? includes = null,
    List<ParameterDeclaration>? primaryParameters = null)
    : ClassDeclaration(name, baseType, inheritances, members, includes, primaryParameters);