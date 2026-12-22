using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;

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

    public static (string Namespace, string Name) Split(TypeName node) => node switch
    {
        GenericTypeName generic => (generic.Namespace, generic.Name),
        QualifiedTypeName qualified when qualified.Type is SimpleTypeName simple => (qualified.Namespace, simple.Name),
        SimpleTypeName simple => (string.Empty, simple.Name),
        _ => (string.Empty, string.Empty)
    };

    public static string NormalizeName(string writtenName) =>
        ParsingUtils.ToPascalCase(ParsingUtils.NormalizeUnitName(writtenName));

    public static bool MatchesDefinition(TypeName node, string definitionNamespace, string definitionName)
    {
        var (ns, writtenName) = Split(node);
        var name = NormalizeName(writtenName);

        return StripArity(definitionName) == name
               && (ns.Length == 0 || definitionNamespace == ns);
    }

    public static string DefinitionName(string name, int typeParameterCount) =>
        typeParameterCount == 0 ? name : $"{name}`{typeParameterCount}";

    public static string LastSegment(string name) => name[(name.LastIndexOf('.') + 1)..];

    public static (string Simple, string? Namespace) SplitQualifiedName(string qualifiedName)
    {
        var lastDot = qualifiedName.LastIndexOf('.');

        return lastDot < 0
            ? (qualifiedName, null)
            : (qualifiedName[(lastDot + 1)..], qualifiedName[..lastDot]);
    }

    public static string StripArity(string name)
    {
        var tick = name.IndexOf('`');
        return tick < 0 ? name : name[..tick];
    }
}
