using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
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
}
