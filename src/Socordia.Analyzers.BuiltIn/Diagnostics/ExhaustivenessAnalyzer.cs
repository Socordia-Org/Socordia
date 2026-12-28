using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Patterns;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC043: a match does not cover every value of its subject and has no catch-all arm. The rule mirrors the
// compiler's exhaustiveness check for bool values, enum members and tagged-union variants.
public sealed class ExhaustivenessAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC043", "Non-exhaustive match", MessageSeverity.Error, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        var enums = UniqueEnums(context);
        var unions = UniqueUnions(context);
        var typeNames = TypeNames(context);

        foreach (var node in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations))
        {
            var match = node is MatchExpression or MatchStatement;
            if (!match || node.Span is not { } span)
                continue;

            var subject = node switch
            {
                MatchExpression expression => expression.Subject,
                MatchStatement statement => statement.Subject,
                _ => null
            };
            var arms = node switch
            {
                MatchExpression expression => expression.Arms,
                MatchStatement statement => statement.Cases,
                _ => []
            };

            if (subject is null)
                continue;

            var subjectType = SubjectType(context, subject);
            if (subjectType is null)
                continue;

            var unguarded = arms.Where(arm => !arm.HasGuard).ToList();
            if (IsCoveredByArms(unguarded, subjectType, enums, unions, typeNames))
                continue;

            var returnType = UsableType(EnclosingFunction(node)?.Signature.ReturnType?.ToString());
            var resultType = node is MatchExpression matchExpr
                ? ExpectedMatchType(matchExpr, returnType) ?? UsableType(context.Semantic?.TypeDisplayOf(context.Unit, node))
                    ?? InferMatchResultType(context, matchExpr)
                : null;

            if (DisjunctionTypeText.TryParse(subjectType, out var disjunction))
            {
                var missing = MissingDisjunctionMembers(disjunction, unguarded, enums, unions, typeNames);
                var payload = new ExhaustivenessMissingCases(ExhaustivenessMissingKind.Variants, missing, null,
                    resultType, returnType);
                context.Report(Descriptor,
                    $"The match is not exhaustive; missing variants: {string.Join(", ", missing)}",
                    span, node: node, payload: payload);
                continue;
            }

            var simple = SimpleName(subjectType);
            if (IsBoolName(simple))
            {
                var covered = new HashSet<bool>();
                foreach (var arm in unguarded)
                {
                    if (arm.Pattern is ConstantPattern { Value: LiteralNode { Value: bool value } })
                        covered.Add(value);
                }

                var missing = new List<string>();
                if (!covered.Contains(true))
                    missing.Add("true");
                if (!covered.Contains(false))
                    missing.Add("false");
                if (missing.Count == 0)
                    continue;

                var payload = new ExhaustivenessMissingCases(ExhaustivenessMissingKind.Values, missing, null,
                    resultType, returnType);
                context.Report(Descriptor,
                    $"The match is not exhaustive; missing values: {string.Join(", ", missing)}",
                    span, node: node, payload: payload);
                continue;
            }

            if (enums.TryGetValue(simple, out var enumDecl))
            {
                var members = EnumMemberNames(enumDecl);
                var missing = members
                    .Where(name => !unguarded.Any(arm => EnumMemberOf(arm.Pattern, enumDecl.Name, members, typeNames) == name))
                    .ToList();
                if (missing.Count > 0)
                {
                    var payload = new ExhaustivenessMissingCases(ExhaustivenessMissingKind.Values, missing,
                        enumDecl.Name, resultType, returnType);
                    context.Report(Descriptor,
                        $"The match is not exhaustive; missing values: {string.Join(", ", missing)}",
                        span, node: node, payload: payload);
                }

                continue;
            }

            if (unions.TryGetValue(simple, out var union) && IsTaggedUnion(union))
            {
                var missing = UnionVariants(union)
                    .Where(variant => !IsCoveredByArms(unguarded, variant, enums, unions, typeNames))
                    .Distinct(StringComparer.Ordinal)
                    .ToList();
                if (missing.Count > 0)
                {
                    var payload = new ExhaustivenessMissingCases(ExhaustivenessMissingKind.Variants, missing, null,
                        resultType, returnType);
                    context.Report(Descriptor,
                        $"The match is not exhaustive; missing variants: {string.Join(", ", missing)}",
                        span, node: node, payload: payload);
                }

                continue;
            }

            var contract = context.Types?.Resolve(new SimpleTypeName(simple), context.Unit);
            if (contract is { Kind: ContractKind.Enum, Cases: { Count: > 0 } enumCases })
            {
                var missing = enumCases
                    .Where(name => !unguarded.Any(arm => EnumMemberOf(arm.Pattern, contract.Name, enumCases, typeNames) == name))
                    .ToList();
                if (missing.Count > 0)
                {
                    var payload = new ExhaustivenessMissingCases(ExhaustivenessMissingKind.Values, missing,
                        contract.Name, resultType, returnType);
                    context.Report(Descriptor,
                        $"The match is not exhaustive; missing values: {string.Join(", ", missing)}",
                        span, node: node, payload: payload);
                }

                continue;
            }

            if (contract is { Kind: ContractKind.Union, Cases: { Count: > 0 } variantCases })
            {
                var knownTypes = new HashSet<string>(typeNames, StringComparer.Ordinal);
                knownTypes.UnionWith(variantCases);
                var missing = variantCases
                    .Where(variant => !IsCoveredByArms(unguarded, variant, enums, unions, knownTypes))
                    .Distinct(StringComparer.Ordinal)
                    .ToList();
                if (missing.Count > 0)
                {
                    var payload = new ExhaustivenessMissingCases(ExhaustivenessMissingKind.Variants, missing, null,
                        resultType, returnType);
                    context.Report(Descriptor,
                        $"The match is not exhaustive; missing variants: {string.Join(", ", missing)}",
                        span, node: node, payload: payload);
                }

                continue;
            }

            ReportCatchAll(context, node, span, resultType, returnType);
        }
    }

    private static void ReportCatchAll(AnalysisContext context, AstNode node, (int Start, int End) span,
        string? resultType, string? returnType)
    {
        var payload = new ExhaustivenessMissingCases(ExhaustivenessMissingKind.CatchAll, [], null, resultType,
            returnType);
        context.Report(Descriptor, "The match is not exhaustive; add a catch-all case (default or _)",
            span, node: node, payload: payload);
    }

    private static bool IsCoveredByArms(IReadOnlyList<MatchArm> arms, string subjectType,
        IReadOnlyDictionary<string, EnumDeclaration> enums, IReadOnlyDictionary<string, UnionDeclaration> unions,
        HashSet<string> typeNames)
    {
        if (arms.Any(arm => arm.IsDefault || IsIrrefutable(arm.Pattern, subjectType, typeNames)))
            return true;

        if (DisjunctionTypeText.TryParse(subjectType, out var disjunction))
            return MissingDisjunctionMembers(disjunction, arms, enums, unions, typeNames).Count == 0;

        var simple = SimpleName(subjectType);
        if (IsBoolName(simple))
        {
            var covered = new HashSet<bool>();
            foreach (var arm in arms)
            {
                if (arm.Pattern is ConstantPattern { Value: LiteralNode { Value: bool value } })
                    covered.Add(value);
            }

            return covered.Contains(true) && covered.Contains(false);
        }

        if (enums.TryGetValue(simple, out var enumDecl))
        {
            var members = EnumMemberNames(enumDecl);
            return members.All(member =>
                arms.Any(arm => EnumMemberOf(arm.Pattern, enumDecl.Name, members, typeNames) == member));
        }

        if (unions.TryGetValue(simple, out var union) && IsTaggedUnion(union))
        {
            return UnionVariants(union)
                .All(variant => IsCoveredByArms(arms, variant, enums, unions, typeNames));
        }

        return false;
    }

    private static List<string> MissingDisjunctionMembers(IReadOnlyList<string> members, IReadOnlyList<MatchArm> arms,
        IReadOnlyDictionary<string, EnumDeclaration> enums, IReadOnlyDictionary<string, UnionDeclaration> unions,
        HashSet<string> typeNames)
    {
        var leaves = members.SelectMany(DisjunctionLeaves).Distinct(StringComparer.Ordinal).ToList();
        var knownTypes = new HashSet<string>(typeNames, StringComparer.Ordinal);
        knownTypes.UnionWith(leaves.Select(member => NameText.SimpleTypeName(member)));
        return leaves.Where(member => !IsCoveredByArms(arms, member, enums, unions, knownTypes)).ToList();
    }

    private static IEnumerable<string> DisjunctionLeaves(string type) =>
        DisjunctionTypeText.TryParse(type, out var members) ? members.SelectMany(DisjunctionLeaves) : [type];

    private static bool IsIrrefutable(Pattern pattern, string? subjectType, HashSet<string> typeNames)
    {
        switch (pattern)
        {
            case DiscardPattern:
            case BindingPattern:
                return true;
            case RangePattern range:
                return !range.HasStart && !range.HasEnd && IsNumeric(subjectType);
            case TypePattern typePattern:
                return Covers(subjectType, typePattern.Type.ToString());
            case NamePattern namePattern:
            {
                var name = TypeNameText.SimpleNameOrText(namePattern.Name);
                return typeNames.Contains(name) && Covers(subjectType, namePattern.Name.ToString());
            }
            case TuplePattern tuple:
                return tuple.Elements.All(element => IsIrrefutable(element, null, typeNames));
            case PositionalPattern positional:
                return Covers(subjectType, positional.Type.ToString())
                    && positional.Elements.All(element => IsIrrefutable(element, null, typeNames));
            case PropertyPattern property:
            {
                if (property.HasType && !Covers(subjectType, property.Type!.ToString()))
                    return false;

                return property.Subpatterns.All(subpattern => IsIrrefutable(subpattern.Pattern, null, typeNames));
            }
            default:
                return false;
        }
    }

    private static bool Covers(string? subjectType, string targetType)
    {
        if (subjectType is null)
            return false;

        var subject = subjectType.Trim();
        var target = targetType.Trim();
        if (subject == target)
            return subject.Length > 0;

        if (subject.IndexOfAny(['<', '|']) >= 0 || target.IndexOfAny(['<', '|']) >= 0)
            return false;

        return (!subject.Contains('.') || !target.Contains('.')) && SimpleName(subject) == SimpleName(target);
    }

    private static string? EnumMemberOf(Pattern pattern, string enumName, IReadOnlyList<string> members,
        HashSet<string> typeNames)
    {
        if (pattern is ConstantPattern
            {
                Value: BinaryOperatorExpression
                {
                    Operator: "::",
                    Left: var left,
                    Right: Identifier identifier
                }
            }
            && string.Equals(ReferencedTypeName(left), enumName, StringComparison.Ordinal)
            && members.Contains(identifier.Name))
        {
            return identifier.Name;
        }

        if (pattern is NamePattern namePattern)
        {
            var name = TypeNameText.SimpleNameOrText(namePattern.Name);
            if (!typeNames.Contains(name) && members.Contains(name))
                return name;
        }

        return null;
    }

    private static List<string> EnumMemberNames(EnumDeclaration enumDecl) =>
        enumDecl.Children.OfType<EnumMemberDeclaration>().Select(member => member.Name.Name).ToList();

    private static string? ReferencedTypeName(AstNode node) => node switch
    {
        Identifier identifier => identifier.Name,
        TypeName typeName => TypeNameText.SimpleNameOrText(typeName),
        BinaryOperatorExpression { Operator: "." or "::", Right: Identifier identifier } => identifier.Name,
        _ => null
    };

    private static string? ExpectedMatchType(MatchExpression expression, string? returnType) =>
        expression.HasParent ? expression.Parent switch
        {
            ReturnStatement => returnType,
            VariableStatement { Type: { } type } when type is not NoTypeName => UsableType(type.ToString()),
            _ => null
        } : null;

    private static string? InferMatchResultType(AnalysisContext context, MatchExpression expression)
    {
        foreach (var arm in expression.Arms)
        {
            var type = arm.Body switch
            {
                LiteralNode literal => PrimitiveName(literal.Value),
                Identifier identifier => FallbackIdentifierType(context, identifier),
                _ => null
            };
            if (type is not null)
                return type;
        }

        return null;
    }

    private static string? PrimitiveName(object? value) => value switch
    {
        bool => "bool",
        sbyte => "i8",
        short => "i16",
        int => "i32",
        long => "i64",
        byte => "u8",
        ushort => "u16",
        uint => "u32",
        ulong => "u64",
        Half => "f16",
        float => "f32",
        double => "f64",
        char => "char",
        string => "string",
        decimal => "decimal",
        _ => null
    };

    private static string? SubjectType(AnalysisContext context, AstNode subject)
    {
        var display = UsableType(context.Semantic?.TypeDisplayOf(context.Unit, subject));
        if (display is not null)
            return display;

        return subject switch
        {
            LiteralNode { Value: bool } => "bool",
            Identifier identifier => FallbackIdentifierType(context, identifier),
            _ => null
        };
    }

    private static string? UsableType(string? display)
    {
        if (string.IsNullOrWhiteSpace(display))
            return null;

        return SimpleName(display).Length == 0 ? null : display;
    }

    private static string? FallbackIdentifierType(AnalysisContext context, Identifier identifier)
    {
        var function = EnclosingFunction(identifier);
        if (function is not null)
        {
            if (function.Body is not null && TypedBindings.Of(function).TryGetValue(identifier.Name, out var type))
                return type;

            foreach (var parameter in function.Signature.Parameters)
            {
                if (parameter.Name == identifier.Name && parameter.Type is { } parameterType)
                    return TypeNameText.SimpleNameOrText(parameterType);
            }
        }

        for (var current = identifier.HasParent ? identifier.Parent : null; current is not null;
             current = current.HasParent ? current.Parent : null)
        {
            if (current is not ClassDeclaration type)
                continue;

            foreach (var field in type.Children.OfType<VariableStatement>())
            {
                if (field.Name == identifier.Name && field.Type is { } fieldType)
                    return TypeNameText.SimpleNameOrText(fieldType);
            }

            foreach (var parameter in type.PrimaryParameters)
            {
                if (parameter.Name == identifier.Name && parameter.Type is { } parameterType)
                    return TypeNameText.SimpleNameOrText(parameterType);
            }
        }

        foreach (var variable in context.Unit.Declarations.Children.OfType<VariableStatement>())
        {
            if (variable.Name == identifier.Name && variable.Type is { } variableType)
                return TypeNameText.SimpleNameOrText(variableType);
        }

        return null;
    }

    private static FunctionDefinition? EnclosingFunction(AstNode node)
    {
        for (var current = node.HasParent ? node.Parent : null; current is not null;
             current = current.HasParent ? current.Parent : null)
        {
            if (current is FunctionDefinition function)
                return function;
        }

        return null;
    }

    private static Dictionary<string, EnumDeclaration> UniqueEnums(AnalysisContext context) =>
        context.Units
            .SelectMany(unit => AstTraversal.DescendantsAndSelfDistinct(unit.Declarations).OfType<EnumDeclaration>())
            .GroupBy(type => type.Name, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);

    private static Dictionary<string, UnionDeclaration> UniqueUnions(AnalysisContext context) =>
        context.Units
            .SelectMany(unit => AstTraversal.DescendantsAndSelfDistinct(unit.Declarations).OfType<UnionDeclaration>())
            .GroupBy(type => type.Name, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);

    private static HashSet<string> TypeNames(AnalysisContext context)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in context.Units.SelectMany(unit =>
                     AstTraversal.DescendantsAndSelfDistinct(unit.Declarations)))
        {
            switch (node)
            {
                case EnumDeclaration type:
                    names.Add(type.Name);
                    break;
                case UnionDeclaration type:
                    names.Add(type.Name);
                    break;
                case ClassDeclaration type:
                    names.Add(type.Name);
                    break;
            }
        }

        return names;
    }

    private static bool IsTaggedUnion(UnionDeclaration union) =>
        !union.IsMemoryUnion && union.CaseTypes.Any();

    private static IEnumerable<string> UnionVariants(UnionDeclaration union) =>
        union.CaseTypes
            .Select(TypeNameText.SimpleNameOrText)
            .Select(SimpleName)
            .Where(name => name.Length > 0);

    private static string SimpleName(string type)
    {
        var name = type.Trim();
        while (name.EndsWith('?'))
            name = name[..^1].TrimEnd();

        var dot = name.LastIndexOf('.');
        var colon = name.LastIndexOf(':');
        var cut = Math.Max(dot, colon);
        return cut >= 0 && cut + 1 < name.Length ? name[(cut + 1)..] : name;
    }

    private static bool IsBoolName(string name) =>
        name is "bool" or "Boolean";

    private static bool IsNumeric(string? type) =>
        type is not null && SimpleName(type) is
            "i8" or "i16" or "i32" or "i64" or "u8" or "u16" or "u32" or "u64"
            or "f32" or "f64" or "isize" or "usize"
            or "sbyte" or "byte" or "short" or "ushort" or "int" or "uint" or "long" or "ulong"
            or "float" or "double" or "decimal" or "nint" or "nuint";
}
