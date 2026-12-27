using System.Collections;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.CodeAnalysis.Mixins.Templates.Syntax;

// Turns a node of the syntax tree into the graph. Every node is described by its kind, its properties and its
// children, so one mechanism covers every node class and none of them needs a case of its own.
public static class SyntaxEncoder
{
    public static TemplateSyntax Encode(AstNode node) => Encode(node, null);

    // `replace` can describe a node its own way. It returns null for a node that is encoded as usual.
    public static TemplateSyntax Encode(AstNode node, Func<AstNode, TemplateSyntax?>? replace)
    {
        if (replace?.Invoke(node) is { } replaced)
            return replaced;

        var properties = new List<KeyValuePair<string, SyntaxValue>>();

        foreach (var pair in node.EnumerateProperties())
            properties.Add(new KeyValuePair<string, SyntaxValue>(pair.Key, EncodeValue(pair.Value, replace)));

        var children = new List<TemplateSyntax>();

        foreach (var child in node.Children)
        {
            // A `$rule` block is read into the rules of the template; it is no code of the member it stands in.
            if (child is AstNode ast && ast is not MixinRule)
                children.Add(Encode(ast, replace));
        }

        return new TemplateSyntax(node.GetType().FullName!, properties, children);
    }

    // A value the graph cannot carry stops the encoding with the name of its type, so a mixin that uses one is found
    // when it is read and never loses a part of its code.
    private static SyntaxValue EncodeValue(object? value, Func<AstNode, TemplateSyntax?>? replace) => value switch
    {
        null => new PrimitiveValue(null),
        string or bool or int or long or double or char => new PrimitiveValue(value),
        Enum enumValue => new EnumValue(enumValue.GetType().FullName!, enumValue.ToString()),
        // A doc comment is kept as the XML it is written as; the decoder reads it back into the same document.
        DocComment doc => new PrimitiveValue(doc.Document.DocumentElement?.InnerXml ?? string.Empty),
        AstNode node => new NodeValue(Encode(node, replace)),
        IList list when ElementTypeOf(list) is { } elementType =>
            new ListValue(elementType.FullName!, [.. list.Cast<object?>().Select(item => EncodeValue(item, replace))]),
        _ => throw new NotSupportedException(
            $"The property value of type '{value.GetType().FullName}' cannot be part of a template.")
    };

    private static Type? ElementTypeOf(IList list) =>
        list.GetType().IsGenericType ? list.GetType().GetGenericArguments()[0] : null;
}
