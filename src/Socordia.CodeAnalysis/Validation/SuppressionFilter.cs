using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;

namespace Socordia.CodeAnalysis.Validation;

// Removes the findings a `@SuppressMessage` annotation covers. The build and the editor both call it, so a suppressed
// finding is hidden in both.
public static class SuppressionFilter
{
    // The findings that no annotation suppresses. Each finding is checked against the innermost declaration around its
    // span, so a suppression on a class does not reach a member written with its own annotation.
    public static bool IsSuppressed(IEnumerable<Declaration> declarations, string descriptorId, (int Start, int End) span)
    {
        var innermost = Innermost(declarations, span);
        return innermost is not null && SuppressMessage.Suppresses(innermost, descriptorId, span);
    }

    private static Declaration? Innermost(IEnumerable<Declaration> declarations, (int Start, int End) span)
    {
        Declaration? best = null;

        foreach (var declaration in Flatten(declarations))
        {
            var declared = declaration.Span;
            if (declared is null || span.Start < declared.Value.Start || span.End > declared.Value.End)
                continue;

            if (best is null || declared.Value.End - declared.Value.Start < best.Span!.Value.End - best.Span.Value.Start)
                best = declaration;
        }

        return best;
    }

    // Every declaration of the document, the nested ones included, so a member is found as well as its class.
    private static IEnumerable<Declaration> Flatten(IEnumerable<Declaration> declarations)
    {
        foreach (var declaration in declarations)
        {
            yield return declaration;

            foreach (var child in Flatten(declaration.Children.OfType<Declaration>()))
                yield return child;
        }
    }
}
