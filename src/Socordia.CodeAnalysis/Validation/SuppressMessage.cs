using Attribute = Socordia.CodeAnalysis.AST.Attribute;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;

namespace Socordia.CodeAnalysis.Validation;

// The `@SuppressMessage(category, id, justification)` attribute. A suppression applies to the findings whose span lies
// inside the declaration it is written on, and only for the id it names.
public static class SuppressMessage
{
    public const string AttributeName = "SuppressMessage";

    // The category and id, written as the two positional strings, and the justification, written as the named argument
    // `Justification = "..."`. Null when the positional strings are missing. The justification is empty when it is absent.
    public static (string Category, string Id, string Justification)? ArgumentsOf(Attribute attribute)
    {
        var positional = attribute.Children.OfType<LiteralNode>()
            .Select(literal => literal.Value as string)
            .ToList();

        if (positional.Count != 2 || positional.Any(value => value is null))
            return null;

        var justification = attribute.Children.OfType<BinaryOperatorExpression>()
            .Where(assign => assign is { Operator: "=", Left: Identifier { Name: "Justification" } })
            .Select(assign => (assign.Right as LiteralNode)?.Value as string)
            .FirstOrDefault() ?? string.Empty;

        return (positional[0]!, positional[1]!, justification);
    }

    // Whether a finding with that id and span is suppressed by the declaration's attributes. An attribute with an empty
    // justification does not suppress, so a suppression always states its reason.
    public static bool Suppresses(Declaration declaration, string descriptorId, (int Start, int End) span)
    {
        var declarationSpan = declaration.Span;
        if (declarationSpan is null || span.Start < declarationSpan.Value.Start || span.End > declarationSpan.Value.End)
            return false;

        foreach (var attribute in declaration.Attributes)
        {
            if (!attribute.Is(AttributeName))
                continue;

            var arguments = ArgumentsOf(attribute);
            if (arguments is null || arguments.Value.Justification.Length == 0)
                continue;

            if (string.Equals(arguments.Value.Id, descriptorId, StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}
