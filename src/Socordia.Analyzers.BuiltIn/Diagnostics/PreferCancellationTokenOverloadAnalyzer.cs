using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;

namespace Socordia.LSP.Analysis;

// SOC035: inside an async function with a CancellationToken parameter, a call to a function that has an overload with a
// CancellationToken should forward the token, so the overload that accepts it is chosen. Like CA2016 in C#.
public sealed class PreferCancellationTokenOverloadAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC035", "Prefer CancellationToken overload", MessageSeverity.Warning, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        var functions = context.Units
            .SelectMany(unit => RuleSupport.Descendants(unit.Declarations))
            .OfType<FunctionDefinition>()
            .Select(function => new FunctionInfo(function, OwnerTypeOf(function)))
            .ToList();

        if (functions.Count == 0)
            return;

        foreach (var call in RuleSupport.Descendants(context.Unit.Declarations).OfType<CallExpression>())
        {
            if (call.Span is not { } span)
                continue;

            if (EnclosingFunction(call) is not { } enclosing || !enclosing.HasModifier(Modifier.Async))
                continue;

            if (TokenParameterOf(enclosing) is not { } tokenParameter)
                continue;

            var scope = ScopeOf(call, enclosing, out var skip);
            if (skip)
                continue;

            var candidates = functions
                .Where(function => function.Function.Signature.Name.Name == call.Callee.Name
                                   && InScope(function, scope))
                .Select(function => function.Function)
                .ToList();

            if (!HasTokenOverload(candidates, call.Arguments.Count()))
                continue;

            var callee = call.Callee.Name;
            context.Report(Descriptor,
                $"Call to '{callee}' does not forward the cancellation token; use the overload that takes a CancellationToken and pass '{tokenParameter.Name}'.",
                span, data: tokenParameter.Name, node: call);
        }
    }

    private static bool HasTokenOverload(IReadOnlyList<FunctionDefinition> candidates, int argumentCount)
    {
        var plain = candidates
            .Where(function => ParametersOf(function).Count == argumentCount
                                && !ParametersOf(function).Any(parameter => IsCancellationToken(parameter.Type)))
            .ToList();
        var token = candidates
            .Where(function => ParametersOf(function) is { Count: var count } parameters
                                && count == argumentCount + 1
                                && IsCancellationToken(parameters[^1].Type))
            .ToList();

        foreach (var plainFunction in plain)
        {
            foreach (var tokenFunction in token)
            {
                if (SameLeadingParameters(ParametersOf(plainFunction), ParametersOf(tokenFunction), argumentCount))
                    return true;
            }
        }

        return false;
    }

    private static bool SameLeadingParameters(IReadOnlyList<ParameterDeclaration> plain,
        IReadOnlyList<ParameterDeclaration> token, int count)
    {
        for (var index = 0; index < count && index < plain.Count && index < token.Count; index++)
        {
            if (plain[index].IsOut != token[index].IsOut
                || ContractSignature.Normalize(plain[index].Type.ToString())
                != ContractSignature.Normalize(token[index].Type.ToString()))
            {
                return false;
            }
        }

        return count <= plain.Count && count <= token.Count;
    }

    private static IReadOnlyList<ParameterDeclaration> ParametersOf(FunctionDefinition function) =>
        function.Signature.Parameters.ToList();

    private static ParameterDeclaration? TokenParameterOf(FunctionDefinition function) =>
        function.Signature.Parameters
            .Where(parameter => IsCancellationToken(parameter.Type))
            .OrderByDescending(parameter => parameter.Name.Equals("cancellationToken", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(parameter => parameter.Name.Contains("token", StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault();

    private static bool IsCancellationToken(TypeName? type)
    {
        if (type is null)
            return false;

        var text = type.ToString().Trim();
        var dot = text.LastIndexOf('.');
        return (dot >= 0 ? text[(dot + 1)..] : text) == "CancellationToken";
    }

    private static FunctionDefinition? EnclosingFunction(AstNode node)
    {
        for (var current = node.HasParent ? node.Parent : null; current is not null; current = current.HasParent ? current.Parent : null)
        {
            if (current is FunctionDefinition function)
                return function;
        }

        return null;
    }

    // The type a method is declared in, or null for a free function.
    private static string? OwnerTypeOf(FunctionDefinition function)
    {
        for (var current = function.HasParent ? function.Parent : null; current is not null; current = current.HasParent ? current.Parent : null)
        {
            if (current is ClassDeclaration type)
                return type.Name;

            if (current is ImplementationDeclaration implementation)
                return LastSegment(implementation.Target.ToString());
        }

        return null;
    }

    private static Scope ScopeOf(CallExpression call, FunctionDefinition enclosing, out bool skip)
    {
        skip = false;

        if (call.HasParent && call.Parent is BinaryOperatorExpression { Operator: "." or "::" } binary && binary.Right == call)
        {
            if (binary.Operator == "::")
            {
                var typeName = PathName(binary.Left) is { } path ? LastSegment(path) : null;
                if (typeName is null)
                {
                    skip = true;
                    return Scope.Any;
                }

                return new Scope(typeName, AllowEnclosing: false);
            }

            if (binary.Left is SelfExpression)
                return new Scope(OwnerTypeOf(enclosing), AllowEnclosing: false);

            if (binary.Left is Identifier receiver && VariableTypeOf(receiver.Name, enclosing) is { } variableType)
                return new Scope(variableType, AllowEnclosing: false);

            // The receiver's type cannot be resolved from the syntax, so no overload is guessed.
            skip = true;
            return Scope.Any;
        }

        // An unqualified call names a free function, or a member of the enclosing type.
        return new Scope(OwnerTypeOf(enclosing), AllowEnclosing: true);
    }

    private static bool InScope(FunctionInfo function, Scope scope)
    {
        if (scope.Owner is null)
            return function.Owner is null;

        if (function.Owner == scope.Owner)
            return true;

        return scope.AllowEnclosing && function.Owner is null;
    }

    private static string? VariableTypeOf(string name, FunctionDefinition function)
    {
        foreach (var parameter in function.Signature.Parameters)
        {
            if (parameter.Name == name)
                return TypeSegment(parameter.Type);
        }

        var body = function.Body;
        if (body is null)
            return null;

        foreach (var variable in RuleSupport.Descendants(body).OfType<VariableStatement>())
        {
            if (variable.Name == name)
                return VariableTypeSegment(variable);
        }

        var owner = OwnerDeclarationOf(function);
        if (owner is not null)
        {
            foreach (var field in owner.Children.OfType<VariableStatement>())
            {
                if (field.Name == name)
                    return VariableTypeSegment(field);
            }
        }

        return null;
    }

    private static ClassDeclaration? OwnerDeclarationOf(FunctionDefinition function)
    {
        for (var current = function.HasParent ? function.Parent : null; current is not null; current = current.HasParent ? current.Parent : null)
        {
            if (current is ClassDeclaration type)
                return type;
        }

        return null;
    }

    private static string? VariableTypeSegment(VariableStatement variable)
    {
        if (variable.Type is { } type && type is not NoTypeName)
        {
            var segment = TypeSegment(type);
            if (segment is not null)
                return segment;
        }

        if (variable.Initializer is BinaryOperatorExpression { Operator: "::" } binary
            && binary.Right is CallExpression { Callee.Name: "new" }
            && PathName(binary.Left) is { } path)
        {
            return LastSegment(path);
        }

        return null;
    }

    private static string? TypeSegment(TypeName? type)
    {
        if (type is null || type is NoTypeName)
            return null;

        return LastSegment(type.ToString());
    }

    private static string? PathName(AstNode node) => node switch
    {
        Identifier identifier => identifier.Name,
        SelfExpression => "self",
        BinaryOperatorExpression { Operator: "." or "::" } binary when PathName(binary.Left) is { } left
            && PathName(binary.Right) is { } right => left + "." + right,
        _ => null
    };

    private static string? LastSegment(string text)
    {
        var cleaned = text.Trim();
        var generic = cleaned.IndexOf('<');
        if (generic >= 0)
            cleaned = cleaned[..generic];

        var dot = cleaned.LastIndexOf('.');
        return dot >= 0 ? cleaned[(dot + 1)..] : cleaned.Length > 0 ? cleaned : null;
    }

    private sealed record FunctionInfo(FunctionDefinition Function, string? Owner);

    private sealed record Scope(string? Owner, bool AllowEnclosing)
    {
        public static Scope Any { get; } = new(null, false);
    }
}
