using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

public class StructDeclaration(
    string name,
    TypeName? baseType,
    List<TypeName> inheritances,
    List<AstNode> members)
    : ClassDeclaration(name, baseType, inheritances, members);