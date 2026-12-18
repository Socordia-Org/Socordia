using System.Collections;
using Socordia.CodeAnalysis.AST;

namespace Socordia.CodeAnalysis.Mixins.Templates.Syntax;

// Turns a node of the syntax tree into the graph. Every node is described by its kind, its properties and its
// children, so one mechanism covers every node class and none of them needs a case of its own.
public static class SyntaxEncoder
{
    public static TemplateSyntax Encode(AstNode node)
    {
        var properties = new List<KeyValuePair<string, SyntaxValue>>();

        foreach (var pair in node.EnumerateProperties())
            properties.Add(new KeyValuePair<string, SyntaxValue>(pair.Key, EncodeValue(pair.Value)));

        var children = new List<TemplateSyntax>();

        foreach (var child in node.Children)
        {
            if (child is AstNode ast)
                children.Add(Encode(ast));
        }

        return new TemplateSyntax(node.GetType().FullName!, properties, children);
    }

    // A value the graph cannot carry stops the encoding with the name of its type, so a mixin that uses one is found
    // when it is read and never loses a part of its code.
    private static SyntaxValue EncodeValue(object? value) => value switch
    {
        null => new PrimitiveValue(null),
        string or bool or int or long or double or char => new PrimitiveValue(value),
        Enum enumValue => new EnumValue(enumValue.GetType().FullName!, enumValue.ToString()),
        AstNode node => new NodeValue(Encode(node)),
        IList list when ElementTypeOf(list) is { } elementType =>
            new ListValue(elementType.FullName!, [.. list.Cast<object?>().Select(EncodeValue)]),
        _ => throw new NotSupportedException(
            $"The property value of type '{value.GetType().FullName}' cannot be part of a template.")
    };

    private static Type? ElementTypeOf(IList list) =>
        list.GetType().IsGenericType ? list.GetType().GetGenericArguments()[0] : null;
}
