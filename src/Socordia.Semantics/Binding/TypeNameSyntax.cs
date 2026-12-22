using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.Semantics.Binding;

public static class TypeNameSyntax
{
    public static TypeName? FromExpression(AstNode node) => node switch
    {
        GenericTypeName generic => generic,
        Identifier identifier => new SimpleTypeName(identifier.Name),
        BinaryOperatorExpression { Operator: "." } qualified => new QualifiedTypeName(qualified),
        _ => null
    };
}
