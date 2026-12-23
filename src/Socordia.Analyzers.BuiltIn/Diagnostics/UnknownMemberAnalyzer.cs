using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Patterns;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Core;

namespace Socordia.LSP.Analysis;

// SOC040: a member is read from a value whose type is a class of the project, and that class and its implement blocks do
// not declare such a member. A class with a base type, interfaces or mixins is skipped, because those can bring members in
// from outside the project.
public sealed class UnknownMemberAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC040", "Unknown member", MessageSeverity.Error, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        var types = TypedBindings.ClassesOf(context.Units);

        foreach (var function in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<FunctionDefinition>())
        {
            if (function.Body is null)
                continue;

            var bindings = TypedBindings.Of(function);

            foreach (var access in AstTraversal.DescendantsAndSelfDistinct(function.Body).OfType<BinaryOperatorExpression>())
            {
                if (access.Operator != "." || access.Left is not Identifier receiver
                    || access.Right is not Identifier member || member.Span is not { } span)
                    continue;

                var patternBinding = PatternScopes.VisibleBindingAt(receiver, receiver.Name);
                string? typeName;
                if (patternBinding is not null)
                {
                    var explicitType = PatternScopes.ExplicitBindingType(patternBinding);
                    if (explicitType is null)
                        continue;

                    var explicitText = explicitType.ToString();
                    var separator = explicitText.LastIndexOf("::", StringComparison.Ordinal);
                    if (separator >= 0)
                        explicitText = explicitText[(separator + 2)..];

                    typeName = explicitText[(explicitText.LastIndexOf('.') + 1)..];
                }
                else if (!bindings.TryGetValue(receiver.Name, out typeName))
                {
                    continue;
                }

                if (!types.TryGetValue(typeName, out var type))
                    continue;

                if (!IsClosed(type) || DeclaresMember(context.Units, type, member.Name))
                    continue;

                context.Report(Descriptor, $"'{type.Name}' has no member '{member.Name}'.", span,
                    data: member.Name, node: member);
            }
        }
    }

    // A class whose members all come from the document: no base type, no interface and no mixin, so its members are
    // exactly the ones declared in the class and in the implement blocks of the project.
    private static bool IsClosed(ClassDeclaration type) =>
        type.BaseType is null && type.Implementations.Count == 0 && type.Includes.Count == 0;

    // The members a class has: the declarations of the class itself and those of every implement block that targets it.
    private static bool DeclaresMember(IEnumerable<CompilationUnit> units, ClassDeclaration type, string name)
    {
        var own = type.Children.OfType<Declaration>();
        var implemented = units
            .SelectMany(unit => unit.Declarations.Children.OfType<ImplementationDeclaration>())
            .Where(implementation => ModuleNames.PathOf(implementation.Target) is var target
                && (target == type.Name || target.EndsWith("." + type.Name, StringComparison.Ordinal)))
            .SelectMany(implementation => implementation.Members.OfType<Declaration>());

        return own.Concat(implemented).Any(declaration => DeclarationNames.Of(declaration) == name);
    }

}
