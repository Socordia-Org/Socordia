using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Core;

namespace Socordia.LSP.Analysis;

// SOC039: a `private` member is read or called from outside the type that declares it. Only the type's own class and its
// implement blocks may reach it.
public sealed class PrivateMemberAccessAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC039", "Private member used outside its type", MessageSeverity.Error, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        var types = context.Units
            .SelectMany(unit => unit.Declarations.Children.OfType<ClassDeclaration>())
            .GroupBy(type => type.Name, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);

        foreach (var function in RuleSupport.Descendants(context.Unit.Declarations).OfType<FunctionDefinition>())
        {
            if (function.Body is null)
                continue;

            var bindings = TypedBindings(function);

            foreach (var access in RuleSupport.Descendants(function.Body).OfType<BinaryOperatorExpression>())
            {
                if (access.Operator != "." || access.Left is not Identifier receiver || access.Right is not Identifier member
                    || member.Span is not { } span)
                    continue;

                if (!bindings.TryGetValue(receiver.Name, out var typeName) || !types.TryGetValue(typeName, out var type))
                    continue;

                if (!IsPrivate(type, member.Name) || IsInsideType(access, type))
                    continue;

                context.Report(Descriptor,
                    $"'{member.Name}' is private to '{type.Name}' and cannot be used from here.",
                    span, data: member.Name, node: member);
            }
        }
    }

    // The parameters and `let` bindings of the function that have a plain type name, by their name. A name bound twice is
    // left out, because its type could be either.
    private static Dictionary<string, string> TypedBindings(FunctionDefinition function)
    {
        var bindings = new Dictionary<string, string>(StringComparer.Ordinal);
        var duplicates = new HashSet<string>(StringComparer.Ordinal);

        void Add(string name, TypeName? type)
        {
            if (type is not SimpleTypeName simple || !bindings.TryAdd(name, simple.Name))
                duplicates.Add(name);
        }

        foreach (var parameter in function.Signature.Parameters)
            Add(parameter.Name, parameter.Type);

        foreach (var variable in RuleSupport.Descendants(function.Body!).OfType<VariableStatement>())
            Add(variable.Name, variable.Type);

        foreach (var name in duplicates)
            bindings.Remove(name);

        return bindings;
    }

    private static bool IsPrivate(ClassDeclaration type, string name) =>
        type.Children.OfType<Declaration>()
            .Where(declaration => DeclarationNames.Of(declaration) == name)
            .Any(declaration => declaration.HasModifier(Modifier.Private));

    // The access is allowed inside the type's own class or in an implement block that targets it.
    private static bool IsInsideType(AstNode node, ClassDeclaration type)
    {
        for (var current = node; current is not null; current = current.HasParent ? current.Parent : null)
        {
            if (ReferenceEquals(current, type))
                return true;

            if (current is ImplementationDeclaration implementation
                && ModuleNames.PathOf(implementation.Target) is var target
                && (target == type.Name || target.EndsWith("." + type.Name, StringComparison.Ordinal)))
                return true;
        }

        return false;
    }
}
