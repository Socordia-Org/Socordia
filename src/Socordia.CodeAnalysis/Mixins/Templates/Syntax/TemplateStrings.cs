using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Literals;

namespace Socordia.CodeAnalysis.Mixins.Templates.Syntax;

// Describes a string of a mixin that names a placeholder (`"SELF"`, `"$field="`) as a node of its own: its parts are
// plain text and markers, so the instantiator writes the text for one type without parsing it again. The parser keeps
// such a string as a literal that holds the marker as text, or as an interpolated string whose text parts the graph of
// a node would lose.
public static class TemplateStrings
{
    // Replaces a string that names a placeholder, and returns null for any other node and for a string without one.
    // A string with a hole of its own, such as `"${count}"`, cannot be described and stops the encoding.
    public static TemplateSyntax? Replace(AstNode node, IReadOnlyCollection<string> parameters,
        IReadOnlyCollection<string> typeParameters)
    {
        var text = node switch
        {
            LiteralNode { Value: string value } => value,
            InterpolatedStringExpression interpolated => Reconstruct(interpolated),
            _ => null
        };

        if (text is null)
            return null;

        var fragments = MixinFragmenter.Fragmentize(text, parameters, typeParameters: typeParameters);

        if (fragments.All(fragment => fragment is TemplateLiteral))
        {
            return node is InterpolatedStringExpression
                ? throw new NotSupportedException("A string with a hole of its own cannot be part of a template.")
                : null;
        }

        var parts = new List<SyntaxValue>(fragments.Count);

        foreach (var fragment in fragments)
        {
            parts.Add(new PrimitiveValue(fragment switch
            {
                // Text next to a marker that still holds a `$` would be read as a hole once it is written out.
                TemplateLiteral literal when literal.Text.Contains('$') =>
                    throw new NotSupportedException("A string mixes a placeholder with a hole of its own."),
                TemplateLiteral literal => literal.Text,
                TemplateSelf => TemplateGraph.MarkerPrefix + "S",
                TemplateMemberName { Kind: MixinMemberKindName.Field } => TemplateGraph.MarkerPrefix + "F",
                TemplateMemberType { Kind: MixinMemberKindName.Field } => TemplateGraph.MarkerPrefix + "T",
                TemplateMemberName { Kind: MixinMemberKindName.Property } => TemplateGraph.MarkerPrefix + "P",
                TemplateMemberType { Kind: MixinMemberKindName.Property } => TemplateGraph.MarkerPrefix + "Q",
                TemplateElementType => TemplateGraph.MarkerPrefix + "E",
                TemplateArgument argument => TemplateGraph.MarkerPrefix + "A:" + argument.Parameter,
                _ => throw new NotSupportedException(
                    $"The placeholder '{fragment.GetType().Name}' cannot stand inside a string.")
            }));
        }

        return new TemplateSyntax(TemplateGraph.StringKind,
            [new KeyValuePair<string, SyntaxValue>("Parts", new ListValue(typeof(string).FullName!, parts))], []);
    }

    // The text an interpolated string was written as, with each hole back as `$name`.
    private static string Reconstruct(InterpolatedStringExpression interpolated) =>
        string.Concat(interpolated.Parts.Select(part => part switch
        {
            InterpolatedStringText text => text.Text,
            InterpolatedStringHole { Alignment: null, Format: null, Value: Identifier name } => "$" + name.Name,
            _ => throw new NotSupportedException("A string with a hole of its own cannot be part of a template.")
        }));
}
