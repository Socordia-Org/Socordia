using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Core;

namespace Socordia.LSP.Analysis;

// SOC036: a value is read by a name that is not visible where it is used. A name is visible when the enclosing function
// or class declares it, when the document declares it at the top level, when a semantic model finds it in the project,
// or when a library the document imports provides it.
public sealed class UnknownVariableAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC036", "Unknown variable", MessageSeverity.Error, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        var topLevel = TopLevelNames(context.Unit);
        var libraries = LibraryNames(context);

        foreach (var function in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<FunctionDefinition>())
        {
            if (function.Body is null)
                continue;

            var visible = VisibleIn(function, topLevel, libraries);
            var locals = AstTraversal.DescendantsAndSelfDistinct(function.Body).OfType<VariableStatement>().ToList();

            foreach (var identifier in AstTraversal.DescendantsAndSelfDistinct(function.Body).OfType<Identifier>())
            {
                if (identifier.Span is not { } span || IsMemberName(identifier))
                    continue;

                if (PatternScopes.IsPropertySubpatternName(identifier)
                    || PatternScopes.DeclaringPatternOf(identifier) is not null)
                    continue;

                if (visible.Contains(identifier.Name) || IsDeclaredBefore(identifier, span, locals)
                    || PatternScopes.VisibleBindingAt(identifier, identifier.Name) is not null
                    || IsKnownProjectName(context, identifier.Name))
                    continue;

                context.Report(Descriptor, $"'{identifier.Name}' is not declared.", span, data: identifier.Name,
                    node: identifier);
            }
        }
    }

    // The names a function sees: its parameters and locals, the members of the class it belongs to, and the top-level
    // names and library names of the document.
    private static HashSet<string> VisibleIn(FunctionDefinition function, HashSet<string> topLevel,
        HashSet<string> libraries)
    {
        var names = new HashSet<string>(topLevel, StringComparer.Ordinal);
        names.UnionWith(libraries);

        // Parameters are visible in the whole body. Locals are checked by their position, see IsDeclaredBefore.
        foreach (var parameter in function.Signature.Parameters)
            names.Add(parameter.Name);

        // Fields and members of the class the function belongs to are visible by their bare name inside it.
        if (function.Parent is ClassDeclaration owner)
        {
            foreach (var member in owner.Children.OfType<Declaration>())
            {
                if (DeclarationNames.Of(member) is { Length: > 0 } memberName)
                    names.Add(memberName);
            }
        }

        return names;
    }

    // A local is visible only after its declaration has ended, and only inside the block that declares it. The end of
    // the declaration is used, so `let x = x + 1` does not see its own `x`.
    private static bool IsDeclaredBefore(Identifier identifier, (int Start, int End) span,
        List<VariableStatement> locals)
    {
        foreach (var local in locals)
        {
            if (local.Name != identifier.Name || local.Span is not { } declared || declared.End > span.Start)
                continue;

            if (local.Parent is not { } block || !Encloses(block, identifier))
                continue;

            return true;
        }

        return false;
    }

    // True when the node is inside the given block, so a local of one block is not visible in a sibling block.
    private static bool Encloses(AstNode block, AstNode node)
    {
        for (var current = node; current is not null; current = current.HasParent ? current.Parent : null)
        {
            if (ReferenceEquals(current, block))
                return true;
        }

        return false;
    }

    // Names declared at the top level of the document, which are visible throughout the file.
    private static HashSet<string> TopLevelNames(CompilationUnit unit)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var declaration in unit.Declarations.Children.OfType<Declaration>())
        {
            if (DeclarationNames.Of(declaration) is { Length: > 0 } name)
                names.Add(name);
        }

        return names;
    }

    // The names the libraries of the references provide to this document: every module the document imports, with the
    // sub-namespaces of a wildcard import, and the implicit System namespace.
    private static HashSet<string> LibraryNames(AnalysisContext context)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        // `NamespacesOf` expands a wildcard import to the namespaces below its path, and adds the implicit System.
        foreach (var module in ModuleNames.NamespacesOf(context.Unit, []))
            names.UnionWith(context.NamesInModule(module));

        return names;
    }

    // A top-level name the project declares in another open document, found through the semantic model when the host
    // provides one. Without a model nothing is found, so the name is reported unless the document declares it.
    private static bool IsKnownProjectName(AnalysisContext context, string name) =>
        context.Semantic is { } semantic && semantic.FindDeclarations(name).Any();

    // True when the identifier names a member of a receiver, directly or as the callee of a call on that member.
    private static bool IsMemberName(Identifier identifier)
    {
        if (identifier.Parent is BinaryOperatorExpression { Operator: "." or "::" } direct)
            return ReferenceEquals(direct.Right, identifier);

        // The callee of a call on the member: `self.Sound()`, where the name sits under the call node.
        if (identifier.Parent is CallExpression call && ReferenceEquals(call.Callee, identifier)
            && call.Parent is BinaryOperatorExpression { Operator: "." or "::" } access)
            return ReferenceEquals(access.Right, call);

        return false;
    }
}
