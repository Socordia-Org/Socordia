using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Patterns;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Statements.Loops;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.Semantics.Types;

namespace Socordia.Semantics.Binding;

// A small, lexical flow model for existing `is` and `match` syntax. It narrows only stable local/parameter/pattern
// names in a positive branch, and falls back to the declared type after a mutation, across a closure or loop, or for
// unsupported patterns.
internal static class FlowTyping
{
    public static string? NarrowedType(Identifier identifier, AstNode binding, CompilationUnit unit,
        Func<Identifier, AstNode?> resolve, TypeResolver resolver)
    {
        if (!IsStableBinding(binding))
            return null;

        if (ReferenceEquals(binding, identifier) && PatternScopes.DeclaringPatternOf(identifier) is not null)
            return null;

        for (var current = identifier.HasParent ? identifier.Parent : null;
             current is not null;
             current = current.HasParent ? current.Parent : null)
        {
            if (current is LambdaExpression)
                return null;

            if (current is MatchArm arm && !PatternScopes.IsWithin(arm.Pattern, identifier)
                && arm.Parent is MatchExpression or MatchStatement
                && NarrowedByPattern(arm.Pattern, unit, resolver) is { } matchType)
            {
                var subject = SubjectOfMatch(arm.Parent);
                if (SameBinding(subject, identifier, binding, resolve)
                    && !IsInvalidated(arm.Guard, null, identifier, binding, resolve)
                    && !IsInvalidated(arm.Body, identifier, identifier, binding, resolve)
                    && !CrossesLoop(arm.Body, identifier))
                    return matchType;
            }

            if (current is IfStatement ifStatement && PatternScopes.IsWithin(ifStatement.Body, identifier)
                && NarrowedInCondition(ifStatement.Condition, identifier, binding, unit, resolve, resolver) is { } ifType
                && !IsInvalidated(ifStatement.Condition, null, identifier, binding, resolve)
                && !IsInvalidated(ifStatement.Body, identifier, identifier, binding, resolve)
                && !CrossesLoop(ifStatement.Body, identifier))
                return ifType;

            if (current is BinaryOperatorExpression { Operator: "&&" or "and" } binary
                && PatternScopes.IsWithin(binary.Right, identifier) && PatternScopes.IsInIfCondition(binary)
                && NarrowedInCondition(binary.Left, identifier, binding, unit, resolve, resolver) is { } andType
                && !IsInvalidated(binary.Left, null, identifier, binding, resolve)
                && !IsInvalidated(binary.Right, identifier, identifier, binding, resolve))
                return andType;
        }

        return null;
    }

    public static string? NarrowedReceiverType(AstNode cursor, string receiver, CompilationUnit unit,
        Func<Identifier, AstNode?> resolve, TypeResolver resolver)
    {
        for (var current = cursor; current is not null; current = current.HasParent ? current.Parent : null)
        {
            if (current is LambdaExpression)
                return null;

            if (current is MatchArm arm && !PatternScopes.IsWithin(arm.Pattern, cursor)
                && arm.Parent is MatchExpression or MatchStatement
                && NarrowedByPattern(arm.Pattern, unit, resolver) is { } matchType)
            {
                var subject = SubjectOfMatch(arm.Parent);
                if (subject is Identifier actual && actual.Name == receiver && resolve(actual) is { } binding
                    && IsStableBinding(binding)
                    && !IsInvalidated(arm.Guard, null, actual, binding, resolve)
                    && !IsInvalidated(arm.Body, cursor, actual, binding, resolve)
                    && !CrossesLoop(arm.Body, cursor))
                    return matchType;
            }

            if (current is IfStatement ifStatement && PatternScopes.IsWithin(ifStatement.Body, cursor)
                && NarrowedReceiverInCondition(ifStatement.Condition, receiver, unit, resolve, resolver) is { } match
                && IsStableBinding(match.Binding)
                && !IsInvalidated(ifStatement.Condition, null, match.Subject, match.Binding, resolve)
                && !IsInvalidated(ifStatement.Body, cursor, match.Subject, match.Binding, resolve)
                && !CrossesLoop(ifStatement.Body, cursor))
                return match.Type;

            if (current is BinaryOperatorExpression { Operator: "&&" or "and" } binary
                && PatternScopes.IsWithin(binary.Right, cursor) && PatternScopes.IsInIfCondition(binary)
                && NarrowedReceiverInCondition(binary.Left, receiver, unit, resolve, resolver) is { } andMatch
                && IsStableBinding(andMatch.Binding)
                && !IsInvalidated(binary.Left, null, andMatch.Subject, andMatch.Binding, resolve)
                && !IsInvalidated(binary.Right, cursor, andMatch.Subject, andMatch.Binding, resolve))
                return andMatch.Type;
        }

        return null;
    }

    // Only a local variable, parameter (excluding `out` parameters) or pattern binding is stable enough for
    // lexical narrowing. Class fields, globals and top-level bindings can be mutated through calls or aliases.
    private static bool IsStableBinding(AstNode binding) => binding switch
    {
        VariableStatement variable => variable.HasParent && variable.Parent is not ClassDeclaration
            and not ImplementationDeclaration and not RootBlock,
        ParameterDeclaration parameter => !parameter.IsOut,
        Identifier identifier => PatternScopes.DeclaringPatternOf(identifier) is not null
            || (identifier.HasParent && identifier.Parent is ForStatement or CatchStatement),
        _ => false
    };

    private static bool CrossesLoop(AstNode boundary, AstNode target)
    {
        for (var node = target.HasParent ? target.Parent : null;
             node is not null && !ReferenceEquals(node, boundary);
             node = node.HasParent ? node.Parent : null)
        {
            if (node is ForStatement or WhileStatement)
                return true;
        }

        return false;
    }

    private static AstNode? SubjectOfMatch(AstNode match) => match switch
    {
        MatchExpression expression => expression.Subject,
        MatchStatement statement => statement.Subject,
        _ => null
    };

    private static string? NarrowedInCondition(AstNode condition, Identifier identifier, AstNode binding,
        CompilationUnit unit, Func<Identifier, AstNode?> resolve, TypeResolver resolver)
    {
        foreach (var pattern in PatternScopes.PositivePatterns(condition))
        {
            if (pattern.Parent is IsPatternExpression isPattern
                && SameBinding(isPattern.Subject, identifier, binding, resolve))
                return NarrowedByPattern(pattern, unit, resolver);
        }

        return null;
    }

    private static (string Type, Identifier Subject, AstNode Binding)? NarrowedReceiverInCondition(AstNode condition,
        string receiver, CompilationUnit unit, Func<Identifier, AstNode?> resolve, TypeResolver resolver)
    {
        foreach (var pattern in PatternScopes.PositivePatterns(condition))
        {
            if (pattern.Parent is IsPatternExpression { Subject: Identifier subject }
                && subject.Name == receiver
                && NarrowedByPattern(pattern, unit, resolver) is { } type
                && resolve(subject) is { } binding)
                return (type, subject, binding);
        }

        return null;
    }

    private static bool SameBinding(AstNode? subject, Identifier identifier, AstNode binding,
        Func<Identifier, AstNode?> resolve) =>
        subject is Identifier subjectIdentifier && subjectIdentifier.Name == identifier.Name
        && ReferenceEquals(resolve(subjectIdentifier), binding);

    // An explicit type pattern (`T x`), a bare type name pattern (`T`) that actually resolves to a type (rather than a
    // constant), or a typed property pattern (`T { ... }`) narrows the subject. Plain bindings, constants, tuples,
    // positional patterns, discards, ranges, and untyped property patterns leave the subject type unchanged.
    private static string? NarrowedByPattern(Pattern pattern, CompilationUnit unit, TypeResolver resolver) =>
        pattern switch
        {
            TypePattern type => ResolveKnownTypeDisplay(type.Type, unit, resolver),
            NamePattern name => ResolveKnownTypeDisplay(name.Name, unit, resolver),
            PropertyPattern { HasType: true, Type: { } type } => ResolveKnownTypeDisplay(type, unit, resolver),
            _ => null
        };

    private static string? ResolveKnownTypeDisplay(TypeName typeName, CompilationUnit unit, TypeResolver resolver)
    {
        var display = AstShapes.TypeDisplay(typeName);
        if (display is null)
            return null;

        if (resolver.FindTypeDeclaration(unit, display) is not null)
            return display;

        var (simple, qualifier) = TypeNameSyntax.SplitQualifiedName(AstShapes.WithoutTypeArguments(display));
        if (qualifier is null && PrimitiveTypeNames.IsPrimitive(simple))
            return display;

        var libraryType = resolver.CreateSymbol(display, unit);
        return libraryType.Kind is not Symbols.TypeSymbolKind.Unknown ? display : null;
    }

    // Checks whether `binding` is mutated anywhere inside `scope` (when `target` is null) or at/before `target`
    // in source order. If a mutation is found anywhere inside `scope` and either node lacks a span, treat it as
    // mutating conservatively so we never emit an unsound narrowing.
    private static bool IsInvalidated(AstNode? scope, AstNode? target, Identifier subject, AstNode binding,
        Func<Identifier, AstNode?> resolve)
    {
        if (scope is null)
            return false;

        foreach (var node in DescendantsAndSelf(scope))
        {
            if (!IsMutationOf(node, subject, binding, resolve))
                continue;

            if (target is null)
                return true;

            if (IsBeforeOrUnknown(node, target))
                return true;
        }

        return false;
    }

    private static bool IsBeforeOrUnknown(AstNode candidate, AstNode target)
    {
        if (candidate.Span is { } candidateSpan && target.Span is { } targetSpan)
            return candidateSpan.Start <= targetSpan.Start;

        return !ReferenceEquals(candidate, target);
    }

    private static bool IsMutationOf(AstNode node, Identifier subject, AstNode binding,
        Func<Identifier, AstNode?> resolve) => node switch
    {
        BinaryOperatorExpression binary when IsAssignment(binary.Operator) =>
            IsSameTarget(binary.Left, subject, binding, resolve)
            || (binary.Operator == "<->" && IsSameTarget(binary.Right, subject, binding, resolve)),
        UnaryOperatorExpression unary when unary.Operator is "++" or "--" =>
            IsSameTarget(unary.Operand, subject, binding, resolve),
        // The call syntax does not mark out arguments. A mutable binding passed by name may escape by reference.
        CallExpression call when binding is VariableStatement { IsMutable: true } or ParameterDeclaration { IsMutable: true } =>
            call.Arguments.Any(argument => IsSameTarget(argument is NamedArgument named ? named.Value : argument,
                subject, binding, resolve)),
        _ => false
    };

    private static bool IsSameTarget(AstNode node, Identifier subject, AstNode binding,
        Func<Identifier, AstNode?> resolve) =>
        node is Identifier target && target.Name == subject.Name && ReferenceEquals(resolve(target), binding);

    private static bool IsAssignment(string op) => op is "=" or "+=" or "-=" or "*=" or "/=" or "%=" or "&=" or "|="
        or "^=" or "<<=" or ">>=" or "<->";

    private static IEnumerable<AstNode> DescendantsAndSelf(AstNode node)
    {
        yield return node;
        foreach (var child in node.Children)
        foreach (var descendant in DescendantsAndSelf(child))
            yield return descendant;
    }
}
