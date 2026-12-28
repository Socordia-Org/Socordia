using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.Semantics.Binding;

/// <summary>
/// Helpers for reading type names written in source, shared by the binder, the semantic model and the type bridge.
/// </summary>
public static class TypeNameSyntax
{
    /// <summary>
    /// Converts an expression node into a type name when the expression is written as one.
    /// </summary>
    /// <param name="node">The expression or type-name node.</param>
    public static TypeName? FromExpression(AstNode node) => node switch
    {
        GenericTypeName generic => generic,
        Identifier identifier => new SimpleTypeName(identifier.Name),
        BinaryOperatorExpression { Operator: "." } qualified => new QualifiedTypeName(qualified),
        _ => null
    };

    /// <summary>
    /// Splits a type name into its written namespace and type-name parts.
    /// </summary>
    /// <param name="node">The type name to split.</param>
    public static (string Namespace, string Name) Split(TypeName node) => node switch
    {
        GenericTypeName generic => (generic.Namespace, generic.Name),
        QualifiedTypeName qualified when qualified.Type is SimpleTypeName simple => (qualified.Namespace, simple.Name),
        SimpleTypeName simple => (string.Empty, simple.Name),
        _ => (string.Empty, string.Empty)
    };

    /// <summary>
    /// Normalizes a written type or unit name to the PascalCase form used for definitions.
    /// </summary>
    /// <param name="writtenName">The name as written in source.</param>
    public static string NormalizeName(string writtenName) =>
        ParsingUtils.ToPascalCase(ParsingUtils.NormalizeUnitName(writtenName));

    /// <summary>
    /// Checks whether a written type name refers to a definition with the given namespace and metadata name.
    /// </summary>
    /// <param name="node">The written type name.</param>
    /// <param name="definitionNamespace">The namespace of the definition.</param>
    /// <param name="definitionName">The metadata name of the definition, including any arity suffix.</param>
    public static bool MatchesDefinition(TypeName node, string definitionNamespace, string definitionName)
    {
        var (ns, writtenName) = Split(node);
        var name = NormalizeName(writtenName);

        return StripArity(definitionName) == name
               && (ns.Length == 0 || definitionNamespace == ns);
    }

    /// <summary>
    /// Returns the metadata definition name for a type, adding an arity suffix for generic definitions.
    /// </summary>
    /// <param name="name">The simple type name.</param>
    /// <param name="typeParameterCount">The number of generic type parameters.</param>
    public static string DefinitionName(string name, int typeParameterCount) =>
        typeParameterCount == 0 ? name : $"{name}`{typeParameterCount}";

    /// <summary>
    /// Returns the last dot-separated segment of a name.
    /// </summary>
    /// <param name="name">The name to inspect.</param>
    public static string LastSegment(string name) => NameText.LastSegment(name);

    /// <summary>
    /// Splits a qualified name into its namespace and simple name.
    /// </summary>
    /// <param name="qualifiedName">The qualified name to split.</param>
    public static (string Simple, string? Namespace) SplitQualifiedName(string qualifiedName) =>
        NameText.SplitLastSegment(qualifiedName);

    /// <summary>
    /// Removes a generic arity suffix such as <c>`1</c> from a metadata name.
    /// </summary>
    /// <param name="name">The metadata name.</param>
    public static string StripArity(string name) => NameText.StripArity(name);

    /// <summary>
    /// Reads the generic arity from a name carrying an arity suffix such as <c>IEnumerable`1</c>.
    /// </summary>
    /// <param name="name">The name to inspect.</param>
    /// <returns>The number of type parameters, or <see langword="null"/> when the name has no arity suffix.</returns>
    public static int? ArityOf(string name)
    {
        var tick = name.IndexOf('`');
        return tick >= 0 && int.TryParse(name.AsSpan(tick + 1), out var arity) ? arity : null;
    }
}
