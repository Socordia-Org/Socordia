using System.Collections;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Macros;

namespace Socordia.CodeAnalysis.Mixins.Templates.Syntax;

// Builds the nodes of the syntax tree from the graph, the reverse of SyntaxEncoder.
public static class SyntaxDecoder
{
    public static AstNode Decode(TemplateSyntax syntax)
    {
        var type = ResolveType(syntax.Kind);
        var node = AstCloner.Create(type);

        foreach (var (key, value) in syntax.Properties)
            node.SetProperty(key, key == nameof(Declaration.DocComment) && value is PrimitiveValue { Value: string xml }
                ? DocCommentOf(xml)
                : DecodeValue(value));

        foreach (var child in syntax.Children)
            node.Children.Add(Decode(child));

        return node;
    }

    // True when every kind, enum and list element of the graph is known to this compiler. A graph written by a compiler
    // whose syntax tree differs is not decoded; the member is rendered from its text instead.
    public static bool CanDecode(TemplateSyntax syntax) =>
        syntax.Kind == TemplateGraph.StringKind
        || (TryResolveType(syntax.Kind) is { } type && typeof(AstNode).IsAssignableFrom(type)
            && syntax.Properties.All(pair => CanDecode(pair.Value))
            && syntax.Children.All(CanDecode));

    private static bool CanDecode(SyntaxValue value) => value switch
    {
        PrimitiveValue => true,
        EnumValue enumValue => TryResolveType(enumValue.EnumType) is { IsEnum: true } type
                               && Enum.IsDefined(type, enumValue.Member),
        NodeValue node => CanDecode(node.Node),
        ListValue list => TryResolveType(list.ElementType) is not null && list.Items.All(CanDecode),
        _ => false
    };

    private static Type? TryResolveType(string fullName) =>
        typeof(AstNode).Assembly.GetType(fullName) ?? Type.GetType(fullName);

    private static object? DecodeValue(SyntaxValue value) => value switch
    {
        PrimitiveValue primitive => primitive.Value,
        EnumValue enumValue => Enum.Parse(ResolveType(enumValue.EnumType), enumValue.Member),
        NodeValue node => Decode(node.Node),
        ListValue list => DecodeList(list),
        _ => throw new NotSupportedException($"The template value '{value.GetType().Name}' is not known.")
    };

    // The same document the parser builds from the comment; a comment written as broken XML is kept as an empty root.
    private static DocComment DocCommentOf(string xml)
    {
        var document = new System.Xml.XmlDocument();

        try
        {
            document.LoadXml($"<root>{xml}</root>");
        }
        catch (System.Xml.XmlException)
        {
            document.LoadXml("<root />");
        }

        return new DocComment(document);
    }

    private static IList DecodeList(ListValue list)
    {
        var elementType = ResolveType(list.ElementType);
        var result = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(elementType))!;

        foreach (var item in list.Items)
            result.Add(DecodeValue(item));

        return result;
    }

    // Types of the syntax tree live in this assembly; the element of a list can also be a type of the framework.
    private static Type ResolveType(string fullName) =>
        typeof(AstNode).Assembly.GetType(fullName) ?? Type.GetType(fullName)
        ?? throw new InvalidOperationException($"The template names the type '{fullName}', which is not known.");
}
