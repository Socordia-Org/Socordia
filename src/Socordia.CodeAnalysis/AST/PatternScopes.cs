using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Patterns;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST;

// The bindings a pattern introduces and the places where they are in scope.
public static class PatternScopes
{
    // Every identifier a pattern binds, in source order. A property subpattern's member name is not a binding.
    public static IEnumerable<Identifier> Bindings(Pattern? pattern)
    {
        switch (pattern)
        {
            case BindingPattern binding:
                yield return binding.Name;
                break;
            case TypePattern { Binding: { } binding }:
                yield return binding;
                break;
            case TuplePattern tuple:
                foreach (var element in tuple.Elements)
                foreach (var binding in Bindings(element))
                    yield return binding;
                break;
            case PositionalPattern positional:
                foreach (var element in positional.Elements)
                foreach (var binding in Bindings(element))
                    yield return binding;
                break;
            case PropertyPattern property:
                foreach (var subpattern in property.Subpatterns)
                foreach (var binding in Bindings(subpattern.Pattern))
                    yield return binding;
                break;
            case PropertySubpattern subpattern:
                foreach (var binding in Bindings(subpattern.Pattern))
                    yield return binding;
                break;
        }
    }

    // The innermost pattern that binds this identifier, or null when the identifier is not a pattern binding.
    public static Pattern? DeclaringPatternOf(Identifier identifier)
    {
        for (var node = identifier.HasParent ? identifier.Parent : null; node is not null;
             node = node.HasParent ? node.Parent : null)
        {
            if (node is Pattern pattern && Bindings(pattern).Any(binding => ReferenceEquals(binding, identifier)))
                return pattern;
        }

        return null;
    }

    // The outermost pattern that contains the given pattern. Property subpatterns are patterns as well and belong to
    // their property pattern.
    public static Pattern RootPatternOf(Pattern pattern)
    {
        var root = pattern;
        while (root.HasParent && root.Parent is Pattern parent)
            root = parent;

        return root;
    }

    // The value matched by the root pattern: the subject of a `match` or of an `is` expression.
    public static AstNode? SubjectOf(Pattern pattern)
    {
        var root = RootPatternOf(pattern);
        if (!root.HasParent)
            return null;

        return root.Parent switch
        {
            IsPatternExpression isPattern when ReferenceEquals(isPattern.Pattern, root) => isPattern.Subject,
            MatchArm arm when ReferenceEquals(arm.Pattern, root) => arm.Parent switch
            {
                MatchExpression match => match.Subject,
                MatchStatement statement => statement.Subject,
                _ => null
            },
            _ => null
        };
    }

    // The explicit type of a pattern binding, when a type pattern introduces it. A plain binding has no explicit type.
    public static TypeName? ExplicitBindingType(Identifier binding)
    {
        for (var node = binding.HasParent ? binding.Parent : null; node is not null;
             node = node.HasParent ? node.Parent : null)
        {
            if (node is TypePattern typePattern && typePattern.Binding is { } declared
                && ReferenceEquals(declared, binding))
                return typePattern.Type;
        }

        return null;
    }

    // True when the identifier is the member name of a property subpattern, such as `radius` in `Circle { radius: 0 }`.
    public static bool IsPropertySubpatternName(Identifier identifier) =>
        identifier.Parent is PropertySubpattern subpattern && ReferenceEquals(subpattern.Name, identifier);

    // The patterns tested positively by a condition: the direct `is` tests of an `&&` chain. Tests behind `||` or `!`
    // do not definitely bind a variable.
    public static IEnumerable<Pattern> PositivePatterns(AstNode? condition)
    {
        switch (condition)
        {
            case IsPatternExpression isPattern:
                yield return isPattern.Pattern;
                break;
            case BinaryOperatorExpression { Operator: "&&" or "and" } binary:
                foreach (var pattern in PositivePatterns(binary.Left))
                    yield return pattern;
                foreach (var pattern in PositivePatterns(binary.Right))
                    yield return pattern;
                break;
        }
    }

    // True when the node is at or below the ancestor.
    public static bool IsWithin(AstNode ancestor, AstNode? node)
    {
        for (var current = node; current is not null; current = current.HasParent ? current.Parent : null)
        {
            if (ReferenceEquals(current, ancestor))
                return true;
        }

        return false;
    }

    // True when the binary `&&` expression is part of the condition of an `if`, directly or as an operand of another
    // `&&` in that condition. Pattern bindings on the left side are only available in the true branch of an `if`.
    public static bool IsInIfCondition(BinaryOperatorExpression binary)
    {
        AstNode current = binary;
        while (current.HasParent)
        {
            var parent = current.Parent;
            if (parent is BinaryOperatorExpression { Operator: "&&" or "and" })
            {
                current = parent;
                continue;
            }

            return parent is IfStatement ifStatement && ReferenceEquals(ifStatement.Condition, current);
        }

        return false;
    }

    // The pattern bindings visible at a node, innermost scope first. A binding is visible in its own declaration, in
    // the guard and body of its match arm, in the body of an `if` whose condition binds it, and on the right side of an
    // `&&` in such a condition.
    public static IEnumerable<Identifier> BindingsVisibleAt(AstNode? node)
    {
        if (node is null)
            yield break;

        if (node is Identifier self && DeclaringPatternOf(self) is not null)
            yield return self;

        for (var current = node; current is not null; current = current.HasParent ? current.Parent : null)
        {
            switch (current)
            {
                case MatchArm arm when !IsWithin(arm.Pattern, node):
                    foreach (var binding in Bindings(arm.Pattern))
                        yield return binding;
                    break;
                case IfStatement ifStatement when IsWithin(ifStatement.Body, node):
                    foreach (var pattern in PositivePatterns(ifStatement.Condition))
                    foreach (var binding in Bindings(pattern))
                        yield return binding;
                    break;
                case BinaryOperatorExpression { Operator: "&&" or "and" } binary
                    when IsWithin(binary.Right, node) && IsInIfCondition(binary):
                    foreach (var pattern in PositivePatterns(binary.Left))
                    foreach (var binding in Bindings(pattern))
                        yield return binding;
                    break;
            }
        }
    }

    // The pattern binding with the given name that is visible at a node, or null.
    public static Identifier? VisibleBindingAt(AstNode? node, string name) =>
        BindingsVisibleAt(node).FirstOrDefault(binding => binding.Name == name);

    // The first of the given bindings with the name.
    public static Identifier? BindingNamed(IEnumerable<Identifier> bindings, string name) =>
        bindings.FirstOrDefault(binding => binding.Name == name);
}
