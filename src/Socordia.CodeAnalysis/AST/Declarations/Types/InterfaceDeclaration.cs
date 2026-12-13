using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

public class InterfaceDeclaration(string name, List<TypeName> inheritances, List<AstNode> members,
    List<MixinReference>? includes = null)
    : ClassDeclaration(name, null, inheritances, members, includes);